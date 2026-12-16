# 安装器（Inno Setup）

安装器把自包含单文件 exe 与 `Assets/` 打成 `with-windows-<版本>-x64-setup.exe`。

## 本地编译

```powershell
# 1. 产出载荷：自包含单文件（必须带 x64；单文件会自动开启 EnableMsixTooling）
dotnet publish src/WithWindows.App/WithWindows.App.csproj -c Release -o dist -p:Platform=x64 -p:SelfContained=true -p:PublishSingleFile=true

# 2. 编译安装器（版本号取自 csproj，保持与 Release 一致）
$ver = [regex]::Match((Get-Content src/WithWindows.App/WithWindows.App.csproj -Raw), '<Version>([^<]+)</Version>').Groups[1].Value
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=$ver installer\WithWindows.iss
```

产物在 `dist-installer\with-windows-<版本>-x64-setup.exe`。

## 行为说明

- 装到 `{autopf}\With Windows`（用户级，`PrivilegesRequired=lowest`，不强制提权）
- 创建开始菜单项；桌面快捷方式为可选；「开机自动启动」为可选任务，写 `HKCU\...\Run` 的同一个值名，与设置页开关一致
- 卸载时删除程序目录与自启项，**不触碰** `%APPDATA%\WithWindows\` 下的用户数据
- 安装器不直接写用户数据；示例待办与脚本由应用首次执行示例初始化时按需创建（含全新安装与升级后的首次启动），已有对应数据或备份时不会覆盖，初始化标记存在时不会重复写入

## 已知事项

- 未签名：首次运行会看到 SmartScreen「未知发布者」，点「更多信息 → 仍要运行」即可；这是设计文档第 10.4 节的既定取舍。
- 向导语言：Inno Setup 6 官方安装包**不含**中文语言文件，因此默认是英文向导。把 `ChineseSimplified.isl` 放到本目录后重新编译，脚本会通过 `#if FileExists` 自动切为中文（不预置该文件以免引入未经审阅的第三方内容）。
- 图标在运行期从磁盘读（`Assets\with-windows.ico`），因此安装包会连 `Assets\` 一起安装。补充两条实测事实，避免误判：
  1. 单文件发布**不会**把 `Content` 复制到 publish 目录；publish 目录里那份 `Assets\` 是 csproj 的 `CopyAssetsToPublish` MSBuild 目标（`AfterTargets="Publish"`）补出来的（仅加 `CopyToPublishDirectory` 不生效），**别把它当冗余删掉**；
  2. 但即使漏了那份副本，单文件 exe 本身也已把 `Assets` 打进包内：运行时 `AppContext.BaseDirectory` 指向解压目录 `%TEMP%\.net\WithWindows\<hash>\`，图标照常可用（实测确认）。
- `Microsoft.CodeAnalysis.CSharp.Scripting` 及其托管依赖由自包含发布流程打包进单文件 exe，不需要目标机器安装 .NET SDK。

## 升级与验证

- 安装器在写入文件前检查 `Local\WithWindows.SingleInstance`。若安装目录中的版本为 `0.13.0` 或更新且正在运行，会执行已安装程序的 `--exit`，等待其保存草稿、对话与窗口状态并释放互斥体后再覆盖文件。更早版本不支持 `--exit`，检测到仍在运行时会中止安装并提示先从通知区域退出，不强制结束进程。
- 发布工作流生成 `SHA256SUMS.txt` 后会立即逐项校验，再生成 GitHub 构建来源证明。安装器与便携包仍未做 Authenticode 代码签名；构建来源证明只证明产物来自该仓库的工作流，不替代代码签名。可以用以下命令核验（文件名替换为实际版本）：

```powershell
gh attestation verify .\with-windows-vX.Y.Z-x64-setup.exe --repo Lifeni/with-windows
```

`SHA256SUMS.txt` 仍可配合 `Get-FileHash -Algorithm SHA256` 对照下载文件的哈希。
