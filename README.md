# cmcc-edu-wlanguard

[![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6)](#)
[![AI-Assisted](https://img.shields.io/badge/AI-Assisted-6e7681)](#)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

中国移动校园网（CMCC-EDU）Portal 自动认证与断网守护工具。单文件绿色运行，基于系统内置 .NET Framework 4.8，无第三方依赖。

![面板](docs/panel.png)

## 特性

- **单文件运行**：图标与清单直接嵌入 `cmcc-edu-guard.exe`，无需附带资源目录或安装运行时。
- **单进程守护**：面板与后台守护合并为单进程，状态变化与日志实时更新，关闭窗口自动收进托盘。
- **免密 Cookie 自动续期**：完成一次完整认证后自动提取并 DPAPI 加密保存 `AUTOAUTH_*` Cookie，后续断网通过单次 GET 恢复，无需重复输密码或发短信。
- **代理 / TUN 隔离**：连通性探测与 Portal 请求显式绕过系统代理，自动排除常见虚拟网卡与 TUN 网段，避免与本地代理软件冲突。
- **原生 Wi-Fi 检测**：通过 Windows `wlanapi.dll` 查询当前 SSID 与绑定网卡，断网、切换热点及 DHCP 未分配地址时自动识别与续租。
- **关机前自动下线**：收到系统关机/重启事件时在 3.5 秒预算内尝试下线，超时自动放行，不阻塞关机。

## 使用

1. 连接到 `CMCC-EDU` 热点，运行 `cmcc-edu-guard.exe`（首次启动自动生成 `config.json`）。
2. 填写手机号，选择登录方式：
   - **静态密码**：填写密码并保存，之后全程自动认证。
   - **动态密码**：保存手机号后点击「发送验证码并登录」，完成一次认证后自动保存免密 Cookie。
3. 底部可勾选「开机自启」并选择启动形态（托盘或窗口）；点击「高级设置」可配置 SSID、Portal 地址、AC 名称与关机下线开关。

> 服务端下发的免密 Cookie 有效期为 90 天，但每月 1 日会重置一次会话。到期或失效后，静态密码模式自动重登，动态密码模式点击一次「发送验证码并登录」或「刷新 Cookie」即可。

## 命令行参数

```text
cmcc-edu-guard.exe [选项]
  (无参数)      启动托盘面板与内置守护
  -tray         启动后最小化到托盘
  -loop         无界面守护模式（按 Ctrl+C 停止）
  -force        按当前模式执行一次认证
  -cookies      仅使用免密 Cookie 认证
  -password     使用静态密码认证
  -logout       执行一次下线
  -diagnose     输出配置、Wi-Fi、本机 IP 与外网连通诊断
  -help         显示帮助
```

## 配置文件

`config.json` 位于程序同目录，常用字段如下（未列出的自定义字段会被原样保留）：

| 字段 | 说明 | 默认值 |
| --- | --- | --- |
| `ssid` | 目标无线 SSID | `CMCC-EDU` |
| `portal` | Portal 根地址；留空时自动识别 | `""` |
| `acName` | AC 名称；留空时自动识别 | `""` |
| `lastPortal` / `lastAcName` | 自动识别后缓存的 Portal 与 AC（供已在线时下线使用） | `""` |
| `triggerUrl` | 触发 AC 重定向的 HTTP 地址 | `http://www.baidu.com/` |
| `loginMode` | `dynamic` 或 `static` | `dynamic` |
| `interval` | 检测间隔（秒，最小 5） | `60` |
| `autoload` | `checked` 勾选自动登录 / `test` 不勾选 | `checked` |
| `guiStartMode` | 自启显示方式：`tray` 或 `taskbar` | `tray` |
| `logoutOnShutdown` | 关机/重启前是否自动下线 | `true` |
| `usernameEnc` / `passwordEnc` / `autoCookiesEnc` | DPAPI 加密后的凭据（绑定当前 Windows 用户） | — |
| `autoCookiesExpire` | 服务端返回的 Cookie 到期时间 | — |
| `dumpCookies` | 调试开关，`true` 时 `auth_headers.log` 记录完整 Cookie | `false` |

旧版配置中的明文 `username`、`password`、`autoCookies` 会在启动加载时自动转换为 DPAPI 密文并移除明文键。跨设备或跨 Windows 账户迁移配置文件时需重新保存账号密码。

## 编译与测试

无需安装 .NET SDK，使用 Windows 自带 `csc.exe` 即可编译并运行测试：

```powershell
# 编译单文件 exe -> dist/cmcc-edu-guard.exe
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 运行单元测试与本地 Mock Portal 集成测试
powershell -ExecutionPolicy Bypass -File .\test.ps1
```

## 适用范围

- 仅适配使用 `style/university/` 认证页面的移动校园网 Portal。
- 免密 Cookie 机制依赖校园 WLAN 套餐，标准资费账号通常不可用。
- 仅面向自有账号自动化认证，不包含任何绕过计费或认证的逻辑。

协议抓包细节与内部结构见 [DESIGN.md](DESIGN.md)，版本变更见 [CHANGELOG.md](CHANGELOG.md)。

## License

[MIT](LICENSE)
