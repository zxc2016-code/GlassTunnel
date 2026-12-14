# AI 桌面助手

入口：主界面右上角 **AI 助手**。使用 OpenAI 兼容的 `/chat/completions` 接口。

## 配置

| 项 | 说明 |
|---|---|
| Base URL | 例如 `https://api.openai.com/v1`、`https://api.siliconflow.cn/v1`、`https://dashscope.aliyuncs.com/compatible-mode/v1` |
| 模型 | 必须是**支持图片输入**的模型（如 `gpt-4o-mini`、`qwen-vl-max`）；纯文本模型不要开启“看屏幕” |
| API Key | 通过 Windows DPAPI 加密保存为 `ai.key`，不写入 `settings.json`，不上传到本项目的任何服务器 |

> API Key 只在本机加密存储；请求直接发往你填写的 Base URL，不经过 GlassTunnel 作者。

## 能力

- 文字对话（Ctrl+Enter 发送）；
- 勾选“允许 AI 看屏幕”后，每次提问附带当前屏幕截图（最高 1280px、JPEG）；
- Function calling：
  - `list_windows`：列出窗口（只读，无需确认）；
  - `focus_window`：聚焦窗口；
  - `open_url`：打开 http/https；
  - `open_app`：启动程序/文件；
  - `type_text`：向当前焦点窗口输入；
  - `press_keys`：发送组合键；
  - `mouse_click`：屏幕坐标点击。
- **除 `list_windows` 外，每个控制动作都会弹窗显示具体参数，必须点“是”才执行。**
- 没有“静默控制”“自动同意”开关；拒绝后 AI 会收到“用户拒绝”。

## 安全与隐私

- 截图可能包含聊天记录、密码、钱包等敏感内容；默认关闭“看屏幕”。
- 不要把 API Key 发到聊天/截图里；Key 只保存在本机 DPAPI。
- `open_app` / `type_text` 属于高风险动作：只在你明确知道 AI 要做什么时确认。
- 本项目没有实现任意 shell 执行工具；`open_app` 仍可能启动任意程序，所以必须逐条确认。
- 模型可能产生错误操作建议；最终执行权在你手里。

## 限制

- 不是“全自动电脑代理”：每步需要确认，不能后台静默操作。
- 需要模型支持 vision/function calling；不同厂商的参数兼容性略有差异。
- 屏幕截图是“当前全屏”，不会理解窗口层级之外的隐藏内容。
- 费用由你的 API 账户承担；长对话会持续消耗 token。

## 示例配置

**OpenAI**
- Base URL：`https://api.openai.com/v1`
- Model：`gpt-4o-mini`

**阿里云百炼（兼容模式）**
- Base URL：`https://dashscope.aliyuncs.com/compatible-mode/v1`
- Model：`qwen-vl-max`

**硅基流动**
- Base URL：`https://api.siliconflow.cn/v1`
- Model：选一个支持视觉的模型

> 如果只做文字对话，可以关闭“允许 AI 看屏幕”，用任意文本模型即可。
