using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GlassTunnel.Core.Configuration;

namespace GlassTunnel.App.Services;

public sealed record AiChatMessage(string Role, string Text, string? ImageBase64 = null);

public sealed record AiToolCall(string Id, string Name, string ArgumentsJson);

public sealed record AiSendResult(string Text, IReadOnlyList<string> ActionLog);

/// <summary>
/// OpenAI 兼容 Chat Completions 客户端（支持 vision + function calling）。
/// API Key 使用 Windows DPAPI 加密保存到 ai.key，不写入 settings.json。
/// </summary>
public sealed class AiService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };
    private readonly SettingsService _settings;

    public AiService(SettingsService settings)
    {
        _settings = settings;
    }

    public AiSettings Settings => _settings.Current.Ai;

    private string KeyPath => Path.Combine(_settings.BaseDirectory, "ai.key");

    public bool HasKey
    {
        get
        {
            try
            {
                return File.Exists(KeyPath) && LoadKey().Length > 0;
            }
            catch
            {
                return false;
            }
        }
    }

    private string LoadKey() => Encoding.UTF8.GetString(Transform(
        Convert.FromBase64String(File.ReadAllText(KeyPath)), protect: false));

    public void SaveKey(string key)
    {
        var bytes = Encoding.UTF8.GetBytes(key.Trim());
        var protectedBytes = Protect(bytes);
        File.WriteAllText(KeyPath, Convert.ToBase64String(protectedBytes), Encoding.ASCII);
    }

    public void ClearKey()
    {
        if (File.Exists(KeyPath))
        {
            File.Delete(KeyPath);
        }
    }

    public async Task<AiSendResult> SendAsync(
        IReadOnlyList<AiChatMessage> history,
        bool includeScreen,
        string? screenBase64,
        Func<AiToolCall, Task<string>> executeTool,
        CancellationToken token = default)
    {
        if (!HasKey)
        {
            throw new InvalidOperationException("尚未填写 API Key。");
        }

        var messages = new JsonArray();
        messages.Add(new JsonObject
        {
            ["role"] = "system",
            ["content"] = Settings.SystemPrompt,
        });

        for (var i = 0; i < history.Count; i++)
        {
            var item = history[i];
            var isLastUser = i == history.Count - 1 && item.Role == "user";
            if (isLastUser && includeScreen && !string.IsNullOrWhiteSpace(screenBase64))
            {
                var content = new JsonArray
                {
                    new JsonObject { ["type"] = "text", ["text"] = item.Text },
                    new JsonObject
                    {
                        ["type"] = "image_url",
                        ["image_url"] = new JsonObject
                        {
                            ["url"] = "data:image/jpeg;base64," + screenBase64,
                        },
                    },
                };
                messages.Add(new JsonObject { ["role"] = "user", ["content"] = content });
            }
            else
            {
                messages.Add(new JsonObject { ["role"] = item.Role, ["content"] = item.Text });
            }
        }

        var actions = new List<string>();
        var key = LoadKey();
        var endpoint = Settings.BaseUrl.TrimEnd('/') + "/chat/completions";

        for (var round = 0; round < 4; round++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
            var body = new JsonObject
            {
                ["model"] = Settings.Model,
                ["messages"] = messages.DeepClone(),
                ["tools"] = BuildTools(),
                ["tool_choice"] = "auto",
            };
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

            using var response = await Http.SendAsync(request, token).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"AI 接口返回 {(int)response.StatusCode}：{Trim(text, 300)}");
            }

            using var document = JsonDocument.Parse(text);
            var message = document.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message");

            var content = message.TryGetProperty("content", out var contentNode) &&
                          contentNode.ValueKind == JsonValueKind.String
                ? contentNode.GetString() ?? string.Empty
                : string.Empty;

            var toolCalls = new List<AiToolCall>();
            var toolArray = default(JsonElement);
            if (message.TryGetProperty("tool_calls", out toolArray) &&
                toolArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var call in toolArray.EnumerateArray())
                {
                    toolCalls.Add(new AiToolCall(
                        call.GetProperty("id").GetString() ?? Guid.NewGuid().ToString("N"),
                        call.GetProperty("function").GetProperty("name").GetString() ?? string.Empty,
                        call.GetProperty("function").GetProperty("arguments").GetString() ?? "{}"));
                }
            }

            if (toolCalls.Count == 0)
            {
                return new AiSendResult(content, actions);
            }

            messages.Add(new JsonObject
            {
                ["role"] = "assistant",
                ["content"] = content,
                ["tool_calls"] = JsonNode.Parse(toolArray.GetRawText()),
            });

            foreach (var call in toolCalls)
            {
                string result;
                try
                {
                    result = await executeTool(call).ConfigureAwait(false);
                    actions.Add($"{call.Name} → {Trim(result, 120)}");
                }
                catch (Exception ex)
                {
                    result = "执行失败：" + ex.Message;
                    actions.Add($"{call.Name} → 失败：{ex.Message}");
                }

                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = call.Id,
                    ["content"] = result,
                });
            }
        }

        return new AiSendResult("（工具调用次数过多，已停止）", actions);
    }

    private static JsonArray BuildTools()
    {
        return new JsonArray
        {
            Tool("list_windows", "列出当前有窗口的进程，便于找到要操作的窗口。",
                new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }),
            Tool("focus_window", "按 PID 聚焦窗口。", Props(("pid", "integer"))),
            Tool("open_url", "用默认浏览器打开 http/https 链接。", Props(("url", "string"))),
            Tool("open_app", "启动一个程序或文件（需要用户确认）。", Props(("command", "string"))),
            Tool("type_text", "向当前焦点窗口输入文本（需要用户确认）。", Props(("text", "string"))),
            Tool("press_keys", "发送组合键，如 CTRL+S、ENTER、ALT+F4（需要用户确认）。", Props(("keys", "string"))),
            Tool("mouse_click", "在屏幕坐标点击鼠标（需要用户确认）。",
                new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["x"] = new JsonObject { ["type"] = "integer" },
                        ["y"] = new JsonObject { ["type"] = "integer" },
                        ["button"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("left", "right") },
                    },
                    ["required"] = new JsonArray("x", "y"),
                }),
        };
    }

    private static JsonObject Tool(string name, string description, JsonObject parameters)
    {
        return new JsonObject
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = name,
                ["description"] = description,
                ["parameters"] = parameters,
            },
        };
    }

    private static JsonObject Props(params (string Name, string Type)[] items)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var (name, type) in items)
        {
            properties[name] = new JsonObject { ["type"] = type };
            required.Add(name);
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = required,
        };
    }

    private static string Trim(string text, int max) =>
        text.Length <= max ? text : text[..max] + "…";

    private static byte[] Protect(byte[] data) => Transform(data, protect: true);

    private static byte[] Transform(byte[] data, bool protect)
    {
        var input = new DataBlob
        {
            Size = data.Length,
            Data = Marshal.AllocHGlobal(data.Length),
        };
        var output = new DataBlob();
        try
        {
            Marshal.Copy(data, 0, input.Data, data.Length);
            var ok = protect
                ? CryptProtectData(ref input, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref output);
            if (!ok)
            {
                throw new CryptographicException("DPAPI 操作失败：" + Marshal.GetLastWin32Error());
            }

            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            return result;
        }
        finally
        {
            if (input.Data != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(input.Data);
            }

            if (output.Data != IntPtr.Zero)
            {
                LocalFree(output.Data);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob input,
        string? description,
        IntPtr entropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        ref DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob input,
        IntPtr description,
        IntPtr entropy,
        IntPtr reserved,
        IntPtr prompt,
        int flags,
        ref DataBlob output);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr handle);
}
