# C# 插件（外部 DLL 扩展）

本文描述 azMUD 的**外部 C# 插件机制**：用户把自己的功能编译成 DLL，在会话里用 `#CSLOAD` 加载，然后由 zScript 通过 `%cs()` 调用，或由插件向 zScript 推送事件。

## 1. 定位与取舍

azMUD 本体保持通用。只有少数用户需要的功能（例如连接自建 QQ 网关、调用本机 Python、接特定硬件）不进入主程序，而作为 DLL 放在主程序之外。

为什么不把这类功能直接写进 azMUD 的 C# 代码：

- 它们不是通用需求，放进主程序会增加所有用户的包体和面。
- 用户改功能不应要求重新编译、重新打包 azMUD。
- 主程序是 `PublishTrimmed=true` + 单文件发布，第三方 SDK 塞进来会放大裁剪/依赖冲突面。

为什么不内嵌 Roslyn 直接编译 `.cs` 源码：

- Roslyn 很重，和当前裁剪/AOT 路线冲突。
- 热编译代码的卸载、版本管理、调试都复杂得多。
- DLL 插件已经能满足"不改主程序就能扩展"这个核心诉求。

本机制的定位是**受控的、轻量的、按会话加载的函数/事件桥**，不是通用插件框架，也不是安全沙箱。

## 2. 总体结构

```
外部 DLL  ──实现──>  AzMud.PluginApi（零依赖接口程序集）
    │
    │  加载 / 调用 / 卸载
    ▼
CSharpPluginHost（每个会话一个，collectible AssemblyLoadContext）
    │
    ├── #CSLOAD / #CSUNLOAD（zScript 命令）
    ├── %cs("插件.函数", 参数...)（zScript 内置函数）
    └── IAzMudApi（Echo / Error / SetStatus / RaiseEvent / Post / Schedule ...）
```

对外**只暴露一个编译期就存在的函数名 `%cs`**。插件函数不注册进 `FunctionTable`，所以不存在"脚本解析时函数还不存在"的问题，编辑器也不会把自定义函数标红。

## 3. SDK：`AzMud.PluginApi`

一个零依赖、零实现的小程序集。插件**只引用它**，不引用 `AzMud.ZScript` / `AzMud.Lua` / `AzMud.App`，也不接触 `ZValue`、`IClientHost`。全部数据用 `string` 传递。

```csharp
namespace AzMud.PluginApi;

public delegate string PluginFunction(string[] args);

public interface IAzMudPlugin
{
    string Name { get; }
    void Initialize(IAzMudApi api);
    void Shutdown();
}

public interface IAzMudApi
{
    void RegisterFunction(string name, PluginFunction fn);
    void UnregisterFunction(string name);

    void Echo(string text);
    void Error(string text);
    void SetStatus(string text);

    /// <summary>线程安全：内部先 Post 回脚本线程再触发事件。</summary>
    void RaiseEvent(string name, params string[] args);

    /// <summary>线程安全：把动作排到会话脚本线程。</summary>
    void Post(Action action);

    /// <summary>在会话脚本线程上延时执行。</summary>
    IDisposable Schedule(TimeSpan delay, Action action);
}
```

`AzMud.PluginApi.dll` 在单文件发布时会被打进 `azMUD.exe`，同时在发布包的 `sdk/` 目录里单独放一份，供插件作者编译引用。插件加载时，宿主会把同名程序集请求解析到主程序已加载的那一份，保证类型身份一致。

## 4. 宿主侧改动

| 位置 | 改动 |
|---|---|
| `src/AzMud.PluginApi/`（新增） | SDK 接口，零依赖 |
| `src/AzMud.Core/Scripting/Contracts.cs` | `IClientHost` 增加 `void Post(Action)` 与 `IPluginHost? PluginHost` |
| `src/AzMud.Core/Scripting/IPluginHost.cs`（新增） | 宿主对插件的抽象：`Load` / `Unload` / `Call` / `IsLoaded` |
| `src/AzMud.Client/Plugins/PluginHost.cs`（新增） | ALC 加载、发现、实例化、函数表、生命周期 |
| `src/AzMud.Client/ClientSession.cs` | 持有一个 `PluginHost`，释放时 `Shutdown()` 所有插件 |
| `src/AzMud.ZScript/Commands/CommandTable.Data.cs` | 注册 `#CSLOAD` / `#CSUNLOAD` |
| `src/AzMud.ZScript/Commands/MiscCommands.cs` | 实现两个命令 |
| `src/AzMud.ZScript/Functions/` | 内置 `%cs()` 函数 |
| `docs/reference/zscript-commands.md` | 命令文档 |

不修改 `FunctionTable.Data.cs`、`ScriptParser`、编辑器补全——对外只有 `%cs` 一个名字。

## 5. 命令与函数

```
#CSLOAD <dll路径> [别名]     # 别名缺省为文件名（去掉 .dll）
#CSUNLOAD <别名>             # 卸载该 DLL 及其所有函数
#CSLIST                      # 列出已加载插件（可选）

%cs("qq.send", "12345", "你好")
%cs("py.exec", "print(1+1)")
%cs("nuget.version", "Newtonsoft.Json")
```

- 相对路径按 `AppContext.BaseDirectory`，再按 `AppContext.BaseDirectory/plugins/` 查找。
- 找不到函数时返回空字符串并写一条诊断；插件函数抛异常时捕获、报错、返回空字符串，不打断脚本线程。
- `%cs()` 在脚本线程**同步**执行。耗时调用会阻塞脚本线程（期间不处理 MUD 数据）；长任务应交给插件自己的后台线程，再通过 `RaiseEvent` 回推。

## 6. 事件回推

插件收到异步消息后，后台线程绝不直接调用 `IClientHost`，而是通过 SDK：

```csharp
_api.RaiseEvent("qq.message", clientId, groupOpenid, content, author);
```

`IAzMudApi.RaiseEvent` 内部 `Post` 回脚本线程再触发，因此和 zScript 的其它事件同线程、无竞态。`%1` 是所有参数空格拼接，`%2` 起依次是各参数；用具名参数最清晰：

```
#EVENT qq.message($cid,$grp,$text,$author) {#SHOW [QQ] $author: $text}
```

## 7. 生命周期与线程

- 每个 `ClientSession` 一个 `CSharpPluginHost`；函数表和 ALC 都是会话级的，不跨会话共享函数实现。
- `IAzMudPlugin.Initialize` 在加载命令的脚本线程上调用；插件可在此注册函数、启动后台线程。
- `Shutdown()` 在 `#CSUNLOAD` 和会话释放时调用；插件必须关闭自己的 socket / 定时器 / 线程。
- 使用 collectible `AssemblyLoadContext`；`Unload()` 是异步的，若有未释放的委托、静态引用或事件订阅，DLL 会驻留到进程结束。第一版约定：卸载后不要立即重新加载同一路径，重跑 onLoad 时加载必须幂等（已加载的别名直接返回成功）。
- `%cs()` 与 `Initialize`/`Shutdown` 都在脚本线程；后台线程只能用 `IAzMudApi` 的线程安全成员。它只传递 `string`，避免跨线程共享复杂对象。
- `Post` 通过 `ClientSession.Post`（"Safe from any thread"）实现；headless 测试默认直接执行 action。

## 8. 安全与故障边界

- **不是沙箱**。DLL 与 azMUD 同进程，具备完整的文件、网络、进程权限。只加载用户明确放入的本地 DLL；不要从网络包或不可信来源加载。
- **没有崩溃隔离**。未捕获异常会中断当前调用；桥接层会 catch 函数/初始化异常，但插件自己启动的后台线程必须自行 try/catch 兜底。
- 不做 Roslyn 源码编译，不做自动 NuGet 还原。插件自己的依赖（SDK、WebSocket 库等）放在插件目录，由 ALC 探测加载。
- `IsAotCompatible` 只对主程序集生效；外部 DLL 运行时加载，不参与裁剪。反射发现部分用 `UnconditionalSuppressMessage` 精确豁免。
- **反射式 JSON 序列化被禁用**：宿主 `AzMud.App.csproj` 设了 `JsonSerializerIsReflectionEnabledByDefault=false`（AOT 设计），这个 AppContext 开关写进 `runtimeconfig.json` 后**对所有运行时加载的 DLL 都生效**。插件里 `JsonSerializer.Serialize(someObject)` / `Deserialize<T>` 会抛 `InvalidOperationException: Reflection-based serialization has been disabled…`。因此插件构造 JSON 请用 `JsonObject`（DOM）、`Utf8JsonWriter` 或 source-generated context，不要用反射式 `JsonSerializer`。`JsonDocument.Parse` 是 DOM 解析，不受影响。qq.dll 的帧写出已改用 `Utf8JsonWriter`。
- **必须关闭 Trim（`-NoTrim`）**：`PublishTrimmed=true` 与"运行时加载外部编译的 DLL"**根本不兼容**，分两层失败：
  1. 程序集层：完整裁剪移除插件元数据引用、但主程序没直接用到的框架程序集，`GetExportedTypes()` 抛 `FileNotFoundException('System.Runtime, …')`。`TrimmerRootAssembly` 保留几个程序集 + ALC 对 `System.*` 显式委托 `Default.LoadFromAssemblyName` 能修掉这一层。
  2. 方法层（**无法靠 root 清单修复**）：裁剪按主程序 IL 的调用图移除"没被主程序调用过"的框架方法。插件 IL 里对 `Console.WriteLine`、`Environment.GetEnvironmentVariable`、`string.ToUpper` 等的方法 token 在裁剪后失效，加载时抛 `MissingMethodException`，甚至 JIT 编译插件方法时就失败。插件是用户任意代码，调用哪些框架方法无法预知，root 清单永远补不齐。
  - 实测：同一加载逻辑在 `PublishTrimmed=true` 下上述方法全部 `MissingMethodException`；`-p:PublishTrimmed=false` 下全部正常、`#CSLOAD` 成功。因此**带插件机制的包必须不裁剪**。`build/package-windows.ps1` 现在**默认不裁剪**（约 75 MB），直接运行即可；显式 `-EnableTrim` 开关才启用裁剪（约 52 MB，Lua/zScript 正常但 `#CSLOAD` 不可用）。单文件 + ReadyToRun 仍保留。
- `#CSLOAD` 失败时错误信息包含阶段、异常类型和 `FileNotFoundException.FileName`（缺失的程序集名）；裁剪抹掉了框架异常消息本身，但这些信息仍可读。

## 9. 路径约定与目录结构

```
azMUD/
  azMUD.exe
  sdk/AzMud.PluginApi.dll        # 编译插件时引用
  plugins/
    qq.dll
    qq.deps.json 等依赖
    py.dll
data/...
```

`#CSLOAD plugins/qq.dll` 在发布目录中指向上述 `plugins/` 子目录。构建脚本负责把 SDK DLL 复制到 `sdk/`，并把 `samples/PyPlugin` 的 `py.dll` 与 `samples/QqPlugin` 的 `qq.dll` 一并放进 `plugins/`（前提是已用 `-c Release` 编译过这两个示例）。

## 9a. 两个随包示例插件

`py.dll` 与 `qq.dll` 都随包提供，编译自 `samples/`。它们只引用 `AzMud.PluginApi`，运行时的框架程序集由主程序提供——所以只有**不裁剪**的包能加载它们。

### qq.dll：复用已有的 QQ 中心网关

QQ 的重活（SDK、登录、频控、图片上传、DDNS）都在独立的 `qq-gateway`（Node.js，公网明文 TCP + JSON 行协议）。这个插件只是一个薄 TCP 客户端，不碰任何 QQ SDK。协议见 `qq-gateway/src/protocol.js`。

```zscript
#CSLOAD plugins/qq.dll qq
#SHOW %cs("qq.id", "jumper")                      // 设定 client id 并向网关注册
#EVENT qq.message($cid,$grp,$text,$author) {#SHOW [QQ] $author: $text}
#SHOW %cs("qq.send", "你好，来自 azMUD")
#SHOW %cs("qq.status")
```

**client id 不写在配置文件里**：由运行时命令 `%cs("qq.id", "jumper")` 设定并注册（如放在会话 `onLoad` 里按实际情况指定）。设定后 `qq.send` / `qq.image` 省略 clientId 时都用这个 id；未设定就直接发消息会返回错误提示。

提供的函数：

| 函数 | 参数 | 说明 |
|---|---|---|
| `qq.id` | `clientId` | **设定当前 client id 并注册**；省略参数则查询当前 id |
| `qq.send` | `text [, clientId]` | `sendqqtext`，clientId 省略时用当前 `qq.id` |
| `qq.image` | `base64 [, caption [, clientId]]` | `sendqq`，图片用 base64（可带 data URI 前缀），clientId 省略时用当前 `qq.id` |
| `qq.register` | `clientId` | 额外注册客户，一个连接可注册多个（不切换当前 id） |
| `qq.unregister` | `clientId` | 撤销客户 |
| `qq.ping` | — | 心跳测试 |
| `qq.status` | — | 返回 `connected/disconnected host:port client=... registered=[...] config=...` |

配置放在 **DLL 同目录的 `plugins/qq.json`**（发布包已带默认模板，直接编辑即可；改完 `#CSUNLOAD qq` → `#CSLOAD plugins/qq.dll qq` 重新读取）。`#CSLOAD` 只接受路径和别名，不传配置。环境变量仍可用且**优先级更高**，适合临时覆盖，无需改文件（不必在启动 azMUD 前设置也可以在插件重新加载后读到，但通常启动前设好最省事）。

| JSON 键 | 环境变量（优先） | 默认 | 说明 |
|---|---|---|---|
| `host` | `AZMUD_QQ_HOST` | `nixi.jumpershao.top` | 网关主机 |
| `port` | `AZMUD_QQ_PORT` | `9443` | 网关端口（明文 TCP） |
| `token` | `AZMUD_QQ_TOKEN` | 空 | `register` 携带的 token |
| `reconnectMs` | `AZMUD_QQ_RECONNECT` | `5000` | 断线重连间隔 ms |
| `heartbeatMs` | `AZMUD_QQ_HEARTBEAT` | `30000` | 心跳间隔 ms |

**不再有 `client` 配置键**：client id 完全由运行时 `%cs("qq.id", "name")` 决定，配置文件和环境变量都不再提供它。

优先级：**内置默认 < qq.json < 环境变量**（非空的环境变量覆盖配置文件）。`#SHOW %cs("qq.status")` 会显示实际使用的配置文件路径，便于确认读的是哪一份。

行为：连接建立后不自动注册任何客户，须显式调用 `qq.id`；断线自动重连并重新注册所有已设定的客户；收到 `qqmsg` 触发 `qq.message` 事件；`#CSUNLOAD qq` 或会话关闭时关闭 socket、取消后台任务。

### py.dll：调用本机 Python

`%cs("py.exec", "print(1+1)")` 把参数用换行拼成代码，用 `Process.Start("python", "-c", code)` 执行并返回 stdout。配置在 DLL 同目录的 `plugins/py.json`（`python` / `timeoutMs`），环境变量 `AZMUD_PYTHON` / `AZMUD_PY_TIMEOUT` 优先覆盖。`python` 可指定绝对路径（如 conda/venv），`timeoutMs` 默认 5000 ms。改完配置需 `#CSUNLOAD py` → `#CSLOAD plugins/py.dll py` 重新读取。这是同步调用，会阻塞脚本线程直到 Python 结束，建议只跑短脚本。

## 10. 实施阶段

1. **阶段一（本次）**：`AzMud.PluginApi` + `#CSLOAD` / `#CSUNLOAD` / `#CSLIST` + `%cs()` + 会话级生命周期。仓库里的 `samples/PyPlugin/` 是一个可直接编译的示例：编译后把 `py.dll` 放进发布目录的 `plugins/`，即可用 `#CSLOAD plugins/py.dll py` 和 `%cs("py.exec", "print(1+1)")` 验证。
2. **阶段二**：按需增加 `#CSLIST`、`IAzMudApi.Schedule` 的取消语义、函数覆盖策略、更清晰的错误诊断。
3. **阶段三**：如有必要，增加 `.csx` 源码支持（编译放在外部 helper 进程，主程序仍按插件方式加载）。

QQBot 不需要把 QQ SDK 搬进 DLL：已有的 `qq-gateway`（Node.js，公网 TCP + JSON 行协议，`register` / `sendqqtext` / `qqmsg`）就是服务端，插件只是一个薄 TCP 客户端。Python 同理：插件是 `Process.Start` 的薄外壳，重活在独立进程里。
