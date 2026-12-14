# GlassTunnel 端口映射 / UDP 设计（未实现）

当前 GlassTunnel 只提供**控制通道**（节点、聊天、Ping、踢人），没有端口转发。
下面的设计用于下一轮实现，避免把“能聊天”误当成“能联机”。

## 目标

- 客户端 A：`127.0.0.1:25565` → 节点 B 的 `127.0.0.1:25565`
- 支持 TCP（Minecraft Java、大多数联机游戏）与 UDP（Bedrock、部分游戏）
- 只转发**用户显式配置**的端口，不做全局 TUN/TAP

## 非目标

- 不是内核虚拟网卡，不接管系统全局流量
- 不做 NAT 打洞/中继公网穿透（那需要 STUN/TURN 或公网服务器）
- 不绕过游戏反作弊，不用于未授权访问

## 协议（在现有长度前缀 JSON 控制通道上扩展）

| 消息 | 方向 | 载荷 |
|---|---|---|
| `tcp-open` | A → 服务器 → B | `{connId, targetIp, targetPort}` |
| `tcp-ready` | B → 服务器 → A | `{connId}` |
| `tcp-data` | 双向 | `{connId, dataBase64}`（≤ 8 KB/帧） |
| `tcp-close` | 双向 | `{connId}` |
| `udp` | A → 服务器 → B | `{targetIp, targetPort, dataBase64}` |

服务器只接受 `targetIp` 为已注册虚拟 IP 的请求；`connId` 由源端生成 GUID。
服务器维护 `connId → (A, B, 队列)`，B 未就绪前缓存有限帧（如 256 帧/连接），超限断开。

## 客户端

1. 为每条映射启动 `TcpListener(IPAddress.Loopback, localPort)`；
2. 接受游戏连接后发 `tcp-open`，本地读循环发 `tcp-data`；
3. 收到 `tcp-open`（作为目标端）时连接 `127.0.0.1:targetPort`，回 `tcp-ready`；
4. `tcp-data` 写入对应 socket；`tcp-close` 关闭；
5. UDP 同理，用 `UdpClient` 绑定本地端口；目标端转发到 `127.0.0.1:targetPort`。

## 安全边界

- 仅密钥校验通过的客户端可加入；
- 服务器拒绝虚拟 IP 之外的转发目标；
- 每连接/总带宽限额，避免被当作开放代理；
- 日志记录映射但**不记录载荷内容**。

## 需要补的测试

- 本机回环：A/B 两个 TunnelService，B 上跑 TCP echo，A 的映射端口应能回显；
- 8 KB 边界、半包/粘包、并发连接、断开清理；
- UDP 单包与丢包行为（不保证可靠）。

## 为什么本轮没直接写

现有控制通道没有流多路复用/背压/半关闭处理；直接塞 base64 数据会导致：
大流量时 WinForm UI 卡顿、内存暴涨、TCP 粘包边界错误。
这一块需要独立 `PortForwardService` + 回环测试，不能靠“看起来能连”交付。
