# Codex Taskbar Glass — 账号后端

Windows 11 任务栏额度磁贴的独立账号后端，只使用 Node.js 内置模块，没有第三方依赖。
本页介绍 `backend.cjs` 和后端测试；完整界面与启动说明见项目 README 和上手指南。

## 文件

| 文件 | 作用 |
| --- | --- |
| `backend.cjs` | 可直接由 PowerShell 5.1 或 C# GUI 以子进程调用的后端 |
| `test/backend.test.cjs` | 使用假 app-server 和临时配置的自动化测试 |
| `package.json` | 测试入口，无依赖 |

## 命令

```bat
node backend.cjs login <uuid>
node backend.cjs read  <uuid>
```

`<uuid>` 是小写或大写 UUID。账号目录固定为：

```
%LOCALAPPDATA%\CodexTaskbarGlass\profiles\<uuid 小写>
```

`login` 会阻塞到官方网页登录完成并核实成功，或超时/失败；成功后 stdout 输出一行
`{"ok":true}`。`read` 成功后输出一行：

```json
{"ok":true,"windows":[{"name":"5 小时","remaining":73,"resetsAt":1900000000},{"name":"7 天","remaining":7,"resetsAt":1900000300}],"count":2}
```

- `windows`：主额度排在第一位（主 bucket 的 primary，再 secondary），其余 bucket 依次在后。
- `remaining`：由官方 `usedPercent` 直接换算的剩余百分比（`100 - usedPercent`），不是猜测值。
- `resetsAt`：官方 unix 秒；字段缺失时为 `null`，不会伪造 0。
- `count`：只取官方 `rateLimitResetCredits.availableCount`；缺失或非法时为 `null`，不会伪造 0。
- 所有窗口都没有真实 `usedPercent` 时返回错误，不返回全 0 的假数据。

失败时一律输出一行：

```json
{"ok":false,"error":"该账号尚未登录，请先登录。"}
```

错误文本为安全中文提示，不包含本地路径、邮箱、令牌或命令行 stderr。

### 编码与退出码

- stdout 只有一行 JSON，且非 ASCII 字符写成 `\uXXXX` 转义，因此 PowerShell 5.1
  的 OEM/UTF-8 代码页差异不会破坏中文；`ConvertFrom-Json` / `System.Text.Json`
  解析后得到正常中文。
- 成功退出码 `0`，失败退出码 `1`；失败时 stdout 仍是合法 JSON，调用方应优先看 `ok`。
- 调用方应设置足够的超时：`login` 默认最多等待 5 分钟，`read` 两次 RPC 合计最多
  35 秒（界面当前给 45 秒），应留出进程启动时间。

## 账号隔离

每个账号有自己的 `CODEX_HOME`，登录和读取都不接触当前默认账号：

1. `CODEX_HOME` 指向 `%LOCALAPPDATA%\CodexTaskbarGlass\profiles\<uuid>`，子进程工作目录
   也是这个专用目录。
2. 启动 `codex.exe app-server --listen stdio://` 时使用从零构造的环境变量：
   - 删除 `CODEX_HOME` 及所有继承的认证类变量（`OPENAI_API_KEY`、`CODEX_API_KEY`、
     `CODEX_ACCESS_TOKEN`、`OPENAI_BASE_URL`、`GITHUB_TOKEN` 等，含用户名下的
     `*_TOKEN` / `*_KEY` / `*_SECRET` / `*_PASSWORD` 形式）；
   - 只保留运行所需的系统变量，再写入指向专用目录的 `CODEX_HOME`。
3. 专用 `config.toml` 强制 `cli_auth_credentials_store = "file"`，并在启动 app-server 时
   再用 `-c cli_auth_credentials_store="file"` 覆盖一次，避免回落到系统凭据库；已有配置的
   其它键和表结构保留。
4. `initialize` 返回的 `codexHome` 如果不等于专用目录，立即失败并提示未隔离。
5. 不读取默认 `%USERPROFILE%\.codex`，不读取任何 `auth.json` 内容；登录后只用
   `stat` 确认专用目录里存在非空 `auth.json`。

## 登录流程

`login` 只做以下只读/登录 RPC：

1. `initialize` → `initialized`
2. `account/login/start`，参数 `{"type":"chatgpt"}`
3. 校验返回的 `authUrl` 必须是 `https://chatgpt.com/...` 或 `https://*.openai.com/...`
4. 用系统默认浏览器打开该地址（`rundll32.exe url.dll,FileProtocolHandler`，不经 shell，
   不拼接命令），由官方 app-server 接收本机回调
5. 等待 `account/login/completed` 通知；`success !== true` 或超时即失败
6. 调用 `account/read`（`refreshToken:false`）确认账号类型为 `chatgpt`
7. 再次确认 `config.toml` 的 file 存储，并确认专用目录的 `auth.json` 存在且非空

不调用 `account/login` 的 API Key 模式，不读取当前账号，不发起模型轮次。

## 读取流程

`read` 只做：

1. `initialize` → `initialized`
2. `account/rateLimits/read`

不调用 `account/read`、`consume`、任何 `turn/*` 或模型接口。账号未登录（专用目录没有
非空 `auth.json`）时直接返回错误，不启动 Codex，也不创建账号目录。

## 测试

```bat
node --test test/backend.test.cjs
```

如果自行把可信来源的 Node 运行时放在程序目录：

```bat
.\node.exe --test test\backend.test.cjs
```

测试只使用：

- 内存里的假 app-server 子进程（`PassThrough` 模拟 stdio）；
- 系统临时目录里的空白隔离配置；
- 假的 `auth.json` 和假额度数据。

不会启动真实 `codex.exe`、不会联网、不会读写真实账号目录。

覆盖点：环境变量清除、专用 `CODEX_HOME`/工作目录、file 存储强制与幂等、官方 URL 校验、
登录成功/取消、单行 ASCII JSON、主额度排序、`remaining`/`resetsAt` 真实性、`count` 只取
`rateLimitResetCredits.availableCount`、未知值不伪装 0、未登录不启动 Codex、RPC 只读集合。
