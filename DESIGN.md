# 设计与协议说明

本文记录 CMCC-EDU Portal 认证协议细节与当前实现架构。

## 1. 模块划分

```text
src/
├─ Program.cs            入口、单实例互斥与窗口唤起事件
├─ Cli.cs                命令行分发、父控制台附加、环境诊断
├─ app.manifest          DPI 感知与 Common Controls 清单
├─ Core/
│  ├─ AppEnv.cs          路径与命令行参数
│  ├─ AppLog.cs          跨进程安全日志与 512KB 自动截断
│  ├─ Config.cs          原子读写、缓存失效、DPAPI 加密与明文迁移
│  ├─ Status.cs          运行状态枚举与快照持久化
│  ├─ Autostart.cs       计划任务管理（自动清理旧版双任务）
│  ├─ ShutdownLogout.cs  关机/重启前限时下线
│  └─ SafeDelete.cs      容错文件删除与操作封装
├─ Net/
│  ├─ WlanNative.cs      wlanapi.dll 原生无线网卡与 SSID 查询
│  ├─ Network.cs         直连连通性探测、物理 IPv4 选择、DHCP 续租
│  ├─ PortalParser.cs    frameset / paramStr / Cookie / 失败原因解析
│  ├─ Portal.cs          Portal HTTP 会话、认证、验证码、短信、下线
│  ├─ LoginRunner.cs     登录策略编排、发现端点持久化、Cookie 续期
│  └─ GuardEngine.cs     单进程守护循环、退避策略、网络变更唤醒
└─ Ui/
   ├─ UiTheme.cs         配色、共享字体缓存、DPI 缩放辅助
   ├─ IconFactory.cs     嵌入资源图标加载与 HICON 释放
   ├─ MainForm*.cs       主面板、托盘交互、单实例唤起监听
   ├─ SettingsDialog.cs  高级设置弹窗
   └─ *.cs               自绘控件与分层菜单
tests/
├─ MockPortalServer.cs   基于 HttpListener 的本地模拟 AC/Portal
└─ TestRunner.cs         解析、配置、退避与端到端认证测试
```

## 2. Portal 协议

### 2.1 完整认证链路

1. 发起普通 HTTP 请求（默认 `http://www.baidu.com/`），未认证时被 AC 302 重定向到 Portal 入口 `http://<portal>/?wlanuserip=<ip>&wlanacname=<ac>&ssid=<ssid>`。
2. 入口页返回外层 `frameset`，包含 `hiddenFrame` 与 `mainFrame`。直接向入口提交表单无效，必须跟进 `mainFrame`。
3. 请求 `mainFrame` 指向的 `/style/university/index.jsp?paramStr=...`，建立服务端会话并从隐藏字段提取动态 `paramStr`。
4. 按需调用 `queryServlet?operate=authfailcount` 检查是否触发图形验证码；动态模式下调用 `getPassword.jsp` 请求短信验证码。
5. `POST /authServlet`，表单字段包括 `paramStr`、`UserType=1`、`pwdType`（`1` 静态 / `2` 动态）、`UserName`、`PassWord`、`autoload`（`checked` / `test`）。
6. 落点为 `logon.jsp` 且外网连通探测通过即认证成功；落点为 `login_fail.jsp` 为失败。

### 2.2 Cookie 免密认证

勾选 `autoload=checked` 完成完整认证后，服务端下发 4 个 `AUTOAUTH_*_UNIVERSITY` 持久 Cookie：

- `AUTOAUTH_USERNAME_UNIVERSITY`
- `AUTOAUTH_VALPERIOD_UNIVERSITY`
- `AUTOAUTH_BOOKTIME_UNIVERSITY`
- `AUTOAUTH_APPLYID_UNIVERSITY`

携带上述 Cookie 访问 Portal 入口页时，服务端返回的 `mainFrame` 会由 `index.jsp` 变为 `/authServlet?paramStr=...`。此时直接 `GET` 该地址即可完成认证，无需 `POST`。若 `mainFrame` 仍指向 `index.jsp`，说明服务端未认可当前 Cookie，需要重新完整登录。

服务端返回的 Cookie `Expires` 为登录时刻 + 90 天，但每月 1 日会统一重置会话，因此界面展示取 `min(Expires, 下月 1 日 00:00)`。

### 2.3 下线与关机下线

下线接口为 `GET /logoutServlet?paramStr=<logon.jsp 中的 paramStr>`，缺少或失效的 `paramStr` 会跳转到 `default/logout.jsp` 报错。

- 认证成功时会缓存本次 `logon.jsp` 的 `paramStr` 以及自动识别到的 `lastPortal` / `lastAcName`。
- 常规或关机下线时优先使用缓存的 `paramStr` 一次请求完成下线；若无内存令牌，则利用缓存的 `lastPortal` 与免密 Cookie 重新获取令牌后下线。
- 收到 `SystemEvents.SessionEnding`（仅关机/重启，忽略注销）后，先停止守护线程再以单请求 1.5s 超时、总预算 3.5s 尝试下线，超时即放行。

## 3. 网络与守护机制

- **代理与 TUN 隔离**：所有 `HttpWebRequest` 显式设置 `Proxy = null`。查询客户端 IPv4 时优先读取目标 SSID 对应的物理无线网卡，回退默认路由时跳过 `127.0.0.0/8`、`169.254.0.0/16`、`198.18.0.0/15` 及常见虚拟/TUN 网卡。
- **连通性探测**：依次直连 `connect.rom.miui.com/generate_204`、`msftconnecttest.com/connecttest.txt` 与 `connectivitycheck.gstatic.com/generate_204`，避免 Portal 劫持返回 200 导致误判在线。
- **唤醒与退避**：守护线程订阅 `NetworkChange` 事件与手动唤醒信号；连续失败按 `interval * 2^n` 退避（上限 1800s），已连接目标 Wi-Fi 但无 IPv4 时以 10s 间隔等待并在超过 30 秒后最多执行 3 次 `ipconfig /renew`。
- **单进程与无头兼容**：GUI 模式下守护运行在进程内后台线程，通过事件直接推送状态和日志；`-loop` 参数仍保留给无界面运行场景，通过命名互斥量与停止事件与 GUI 互斥协调。

## 4. 安全与配置

- `Config.Load` 与 `Config.Save` 使用跨进程命名互斥量与唯一临时文件原子替换，保存后在 `finally` 块中清除读缓存。
- 凭据使用 `ProtectedData.Protect(..., DataProtectionScope.CurrentUser)` 加密，加密异常直接中止保存，不降级为明文。
- 日志文件采用跨进程互斥追加写入，超过 512 KB 时自动保留末尾 1000 行。
