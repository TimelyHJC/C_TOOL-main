# C_TOOL 插件教程

本文基于当前仓库代码生成，适用于 C_TOOL AutoCAD 2024 插件的安装、使用、构建、打包和 GitHub Release 发布。

## 1. 项目定位

C_TOOL 是一套面向 AutoCAD 2024 的 Windows 插件工作区，核心插件使用 C#/.NET Framework 4.8 开发，安装器使用 .NET 8 Windows Forms 开发。

当前代码只保留 AutoCAD 2024 支持：

```text
C_TOOL_2024.bundle
```

插件通过 Autodesk Application Bundle 布局组织，核心加载清单是：

```text
C_TOOL_2024.bundle/PackageContents.xml
```

清单中自动加载的 DLL：

| 模块 | DLL | 用途 |
| --- | --- | --- |
| C_TOOL | `C_TOOL_NetFx.dll` | 主面板、图层快捷、常用绘图工具 |
| V_YYY | `V_YYY_NetFx.dll` | 系统配置、标注样式、打印与保存 |
| V_AAA | `V_AAA_NetFx.dll` | 文件夹图块库 |
| V_BBB | `V_BBB_NetFx.dll` | 设备清单、设备块、块属性 |
| V_DDD | `V_DDD_NetFx.dll` | 文字、引线、智能标注 |
| V_QQQ | `V_QQQ_NetFx.dll` | 批量打印 |

命令字符串统一维护在：

```text
src/C_toolsShared/C_toolsCommandIds.cs
```

命令说明和面板目录说明集中维护在：

```text
src/C_toolsPlugin/FeatureCommandCatalog.cs
```

## 2. 安装教程

### 2.1 使用安装器安装

推荐使用安装器：

```text
C_TOOL_Setup.exe
```

安装前建议关闭 AutoCAD 2024，避免正在加载的 DLL 被占用。

安装器会完成这些工作：

1. 扫描安装器同目录或 `Bundles` 子目录中的 `*.bundle`。
2. 只安装 AutoCAD 2024 对应的 `C_TOOL_2024.bundle`。
3. 将插件复制到安装目录的 `Plugin` 子目录。
4. 写入 AutoCAD 受信任路径。
5. 写入 AutoCAD 启动加载注册表项。
6. 初始化用户数据目录。
7. 复制初始字体、打印样式等辅助文件。

默认安装父目录：

```text
D:\
```

如果没有 `D:\`，则使用当前用户的文档目录。

默认安装文件夹名：

```text
C_tool插件
```

安装后的典型目录结构：

```text
C_tool插件/
  Plugin/
    C_TOOL_2024.bundle/
      PackageContents.xml
      Contents/
        Win64/
          C_TOOL_NetFx.dll
          V_YYY_NetFx.dll
          V_AAA_NetFx.dll
          V_BBB_NetFx.dll
          V_DDD_NetFx.dll
          V_QQQ_NetFx.dll
  User/
    C_TOOL/
      Support/
  AA图库/
```

安装器写入的注册表位置：

```text
HKCU\Software\C_TOOL
```

常见值：

| 名称 | 含义 |
| --- | --- |
| `InstallRoot` | 插件安装根目录 |
| `PluginFolder` | bundle 所在插件目录 |
| `UserDataRoot` | 插件自动数据目录 |
| `InstalledVersion` | 已安装版本 |
| `UpdateManifestUrl` | 自定义在线更新清单地址 |

### 2.2 手动检查是否加载成功

安装完成后打开 AutoCAD 2024，在命令行输入：

```text
C_TOOL
```

如果主面板打开，说明插件已加载成功。

也可以输入这些主入口命令验证各模块：

| 命令 | 模块 |
| --- | --- |
| `C_TOOL` | 主面板 |
| `V_YYY` | 系统配置 |
| `V_AAA` | 图块库 |
| `V_BBB` | 设备清单 |
| `V_DDD` | 文字标注 |
| `V_QQQ` | 批量打印 |

## 3. 用户命令速查

### 3.1 主面板与常用工具

| 命令 | 功能 |
| --- | --- |
| `C_TOOL` | 打开 C_TOOL 集成面板 |
| `F_Layer` | 图层快捷命令 |
| `F_Hatch` | 按图层快捷配置启动填充 |
| `F_PickHatchStyle` | 从图中拾取填充样式 |
| `F_HatchLayer` | 切换图层后启动填充 |
| `F_HatchFixLayer` | 修正最近创建填充对象的图层 |
| `F_SW` | 锁定布局视口 |
| `F_FW` | 解锁布局视口 |
| `F_GV` | 显示布局视口比例 |
| `F_VW` | 按模型框选范围创建布局视口 |
| `F_DD` | 保留所选对象所在图层并关闭其他图层，再次执行恢复 |
| `F_XG` | 切换线对象线型、比例、颜色和图层 |
| `F_DE` | 打开标注比例浮动面板 |
| `F_CAR` | 读取封闭图形面积并换算平方米 |
| `F_AD` | 文字数字递增复制 |
| `F_ZZ` | 将对象居中到矩形框中心 |
| `F_JX` | 多个矩形合并为闭合图形 |
| `F_DK` | 识别矩形范围并生成折空符号 |
| `F_AQ` | 从布局视口内部切回纸空间 |
| `F_RF` | 原地镜像，保持文字方向 |
| `F_SSR` | 按选区中心旋转 180 度 |
| `F_SS` | 水平构造线 |
| `F_XX` | 垂直构造线 |
| `F_WB` | 对象绘图次序后置 |
| `F_SB` | 对象绘图次序前置 |
| `F_HB` | 根据填充生成边界 |
| `F_JT` | 快速箭头 |
| `F_SQT` | 快速墙体 |
| `F_WCC` | 墙面完成面 |

### 3.2 V_YYY 系统配置

| 命令 | 功能 |
| --- | --- |
| `V_YYY` | 打开系统配置浮窗 |
| `YY` | `V_YYY` 短别名 |
| `F_YYY` | 打开系统配置并切到标注样式页 |
| `F_YYY_PRINTSAVE` | 打开系统配置并切到打印与保存页 |

系统配置包含：

- 标注样式配置。
- 打印与保存配置。
- 路径说明。
- 从 `.arg` 安全应用系统配置。

### 3.3 V_AAA 图块库

| 命令 | 功能 |
| --- | --- |
| `V_AAA` | 打开文件夹图块面板 |
| `AA` | `V_AAA` 短别名 |
| `F_QL` | 调用图块列表扩展 |

V_AAA 可浏览目录中的 DWG，并将当前图纸中的图块导入图库。

`F_QL` 对应的可选扩展源码在：

```text
src/QlPlugin
```

构建脚本会尝试编译并同步 `QlPlugin.dll` 到 `C_TOOL_2024.bundle/Contents/Win64`。如果没有可用的 QlPlugin，`F_QL` 会依赖运行时或手工发现。

### 3.4 V_BBB 设备清单

| 命令 | 功能 |
| --- | --- |
| `V_BBB` | 打开设备清单输出浮窗 |
| `BB` | `V_BBB` 短别名 |
| `F_zsx` | 将 DBText/MText 转为带“设备名称”属性的块参照 |
| `F_AB` | 选择对象创建设备块 |
| `F_BV` | 刷新或同步块属性参照 |

V_BBB 主要用于读取图块显示设备名称，并输出 Excel 设备清单。

### 3.5 V_DDD 文字标注

| 命令 | 功能 |
| --- | --- |
| `V_DDD` | 打开文字标注浮窗 |
| `DD` | `V_DDD` 短别名 |
| `F_DddLeader` | 交互式插入多重引线 |
| `F_DA` | 对齐标注 |
| `F_DC` | 线性标注 |
| `F_DF` | 标注文字避让 |
| `F_DV` | 合并尺寸 |
| `F_DQQ` | 外包总尺寸 |
| `F_DDE` | 标注脚编辑 |
| `F_TextEditFix` | 修复 AutoCAD 文字编辑器设置 |
| `F_ED` | 文字快改 |
| `F_TTM` | 单行文字转多行文字 |
| `F_DDC` | 文字转引线 |
| `F_AT` | 匹配文字内容 |
| `F_TM` | 文字居中 |
| `F_DS` | 上下快调 |
| `F_DZ` | 左右快调 |

V_DDD 适合文字、标注、多重引线相关高频操作。

### 3.6 V_QQQ 批量打印

| 命令 | 功能 |
| --- | --- |
| `V_QQQ` | 打开批量打印浮窗 |
| `QQ` | `V_QQQ` 短别名 |

V_QQQ 的设置入口会跳转到 `V_YYY` 的“打印与保存”页，并按该页保存的参数出图。

## 4. 开发环境准备

本仓库构建需要：

- Windows。
- AutoCAD 2024，默认路径为 `C:\Program Files\Autodesk\AutoCAD 2024`。
- .NET SDK。
- PowerShell。
- 如果要自动发布 GitHub Release，还需要 Git、GitHub CLI。

构建前可运行环境检查：

```powershell
powershell -ExecutionPolicy Bypass -File .\preflight.ps1 -EnvironmentOnly
```

如果 AutoCAD 2024 安装路径不是默认路径：

```powershell
powershell -ExecutionPolicy Bypass -File .\preflight.ps1 -EnvironmentOnly -Acad2024InstallPath "D:\Autodesk\AutoCAD 2024"
```

要求 GitHub CLI 也可用：

```powershell
powershell -ExecutionPolicy Bypass -File .\preflight.ps1 -EnvironmentOnly -RequireGitHubCli
```

## 5. 构建 bundle

构建 AutoCAD 2024 bundle：

```powershell
powershell -ExecutionPolicy Bypass -File .\build-bundles.ps1 -Target 2024 -Configuration Release
```

构建并生成 zip：

```powershell
powershell -ExecutionPolicy Bypass -File .\build-bundles.ps1 -Target 2024 -Configuration Release -CreateZip
```

指定版本号：

```powershell
powershell -ExecutionPolicy Bypass -File .\build-bundles.ps1 -Target 2024 -Configuration Release -Version 1.0.4 -CreateZip
```

输出文件：

```text
C_TOOL_2024.bundle/
C_TOOL_2024.bundle.zip
```

构建脚本会按顺序编译：

1. `src/C_toolsPlugin/C_toolsPlugin.csproj`
2. `src/C_toolsSysPlugin/C_toolsSysPlugin.csproj`
3. `src/C_toolsAaaPlugin/C_toolsAaaPlugin.csproj`
4. `src/C_toolsBbbPlugin/C_toolsBbbPlugin.csproj`
5. `src/C_toolsDddPlugin/C_toolsDddPlugin.csproj`
6. `src/C_toolsQqqPlugin/C_toolsQqqPlugin.csproj`

完成后会检查 `C_TOOL_2024.bundle/Contents/Win64` 中是否存在必要 DLL。

## 6. 构建安装器

构建安装器：

```powershell
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1 -Configuration Release -SingleFile -IncludeBundles -SyncToRoot
```

输出到仓库根目录：

```text
C_TOOL_Setup.exe
C_TOOL_Setup.pdb
```

`-IncludeBundles` 会把根目录下的 `C_TOOL_2024.bundle` 一起打进安装器发布目录。

`-SyncToRoot` 会把安装器产物复制回仓库根目录，方便直接作为 Release 资产上传。

## 7. 发布前预检

发布前建议运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\preflight.ps1 -Configuration Release
```

预检会做这些事：

1. 检查 `dotnet` 和 `powershell`。
2. 检查 AutoCAD 2024 API DLL：
   - `AcCoreMgd.dll`
   - `AcDbMgd.dll`
   - `AcMgd.dll`
   - `AdWindows.dll`
3. 构建 bundle。
4. 生成 bundle zip。
5. 构建安装器。

如果只想跳过安装器：

```powershell
powershell -ExecutionPolicy Bypass -File .\preflight.ps1 -Configuration Release -SkipInstaller
```

如果只想跳过 bundle zip：

```powershell
powershell -ExecutionPolicy Bypass -File .\preflight.ps1 -Configuration Release -SkipBundleZip
```

## 8. GitHub Release 发布

当前仓库远程地址：

```text
https://github.com/TimelyHJC/C_TOOL-main.git
```

发布脚本是：

```text
release.ps1
```

版本号必须符合下面格式：

```text
v1.2.3
v1.2.3-beta.1
v1.2.3-rc.1
```

推荐发布命令：

```powershell
powershell -ExecutionPolicy Bypass -File .\release.ps1 -Version v1.0.4
```

这个命令会自动完成：

1. 构建 `C_TOOL_2024.bundle`。
2. 生成 `C_TOOL_2024.bundle.zip`。
3. 构建 `C_TOOL_Setup.exe`。
4. 生成 `latest.json`。
5. 创建并推送 Git tag。
6. 创建 GitHub Release。
7. 上传 Release 资产。

最终 Release 资产：

```text
C_TOOL_2024.bundle.zip
C_TOOL_Setup.exe
latest.json
```

发布预览版：

```powershell
powershell -ExecutionPolicy Bypass -File .\release.ps1 -Version v1.0.4-beta.1 -Prerelease
```

只生成本地发布资产，不创建 tag，不上传 GitHub：

```powershell
powershell -ExecutionPolicy Bypass -File .\release.ps1 -Version v1.0.4 -SkipGitHubRelease -SkipTag
```

只把 bundle zip 上传到已有 Release：

```powershell
powershell -ExecutionPolicy Bypass -File .\release.ps1 -Version v1.0.4 -UploadBundlesToExistingRelease
```

## 9. 在线更新说明

安装器默认更新清单地址：

```text
https://github.com/TimelyHJC/C_TOOL-main/releases/latest/download/latest.json
```

也可以用环境变量覆盖：

```powershell
setx C_TOOL_UPDATE_MANIFEST_URL "https://example.com/c-tool/latest.json"
```

或写入注册表：

```text
HKCU\Software\C_TOOL\UpdateManifestUrl
```

`latest.json` 的核心字段：

| 字段 | 含义 |
| --- | --- |
| `schemaVersion` | 清单格式版本 |
| `version` | 插件版本 |
| `cad` | CAD 版本，目前为 `2024` |
| `bundleName` | bundle 名称 |
| `bundleZipUrl` | bundle zip 下载地址 |
| `bundleZipSha256` | bundle zip SHA256 |
| `setupUrl` | 安装器下载地址 |
| `releaseNotes` | 更新说明 |
| `publishedAtUtc` | 发布时间 |

如果使用 GitHub Release 发布，`release.ps1` 会自动把 `bundleZipUrl` 和 `setupUrl` 写成当前 release 资产的完整下载地址。

如果使用内网共享目录，可生成相对路径清单：

```powershell
powershell -ExecutionPolicy Bypass -File .\release.ps1 -Version v1.0.4 -SkipGitHubRelease -SkipTag
```

目录结构示例：

```text
\\192.168.1.10\C_TOOL_Update\
  latest.json
  releases\
    v1.0.4\
      C_TOOL_2024.bundle.zip
      C_TOOL_Setup.exe
```

客户端配置：

```powershell
setx C_TOOL_UPDATE_MANIFEST_URL "\\192.168.1.10\C_TOOL_Update\latest.json"
```

## 10. 修改命令或新增功能

新增命令时建议按现有结构处理：

1. 在 `src/C_toolsShared/C_toolsCommandIds.cs` 中添加命令字符串。
2. 在对应模块的 `*PluginCommandIds.cs` 中添加语义别名。
3. 在对应 `*Commands.cs` 中添加 `[CommandMethod]` 入口。
4. 将具体业务逻辑放到 `*Service.cs` 中。
5. 如需出现在命令目录或 Ribbon，更新 `src/C_toolsPlugin/FeatureCommandCatalog.cs`。
6. 如果涉及 UI，优先沿用现有 WPF 窗口和 shared theme。
7. 添加或更新测试。
8. 运行预检。

命令实现应遵循现有 AutoCAD .NET 模式：

- 获取当前文档和编辑器。
- 写数据库前使用正确的文档和事务上下文。
- 系统变量修改后需要恢复。
- 模态命令和浮窗命令要区分清楚。
- 用户取消、无选择、无有效对象时给出简洁提示。

## 11. 常见问题

### 11.1 构建时找不到 AcCoreMgd.dll

确认 AutoCAD 2024 安装路径是否正确。默认路径：

```text
C:\Program Files\Autodesk\AutoCAD 2024
```

如果路径不同，构建时传入：

```powershell
powershell -ExecutionPolicy Bypass -File .\build-bundles.ps1 -Target 2024 -Configuration Release -Acad2024InstallPath "你的AutoCAD路径"
```

### 11.2 安装或更新时提示 DLL 无法覆盖

通常是 AutoCAD 2024 正在占用插件 DLL。关闭 AutoCAD 后重试。

### 11.3 AutoCAD 启动后没有命令

检查：

1. 是否安装到 `Plugin/C_TOOL_2024.bundle`。
2. `PackageContents.xml` 是否存在。
3. `Contents/Win64` 下 DLL 是否完整。
4. AutoCAD 受信任路径是否包含插件目录。
5. 注册表启动加载项是否写入成功。

### 11.4 GitHub Release 上传失败

检查：

1. 是否安装 GitHub CLI。
2. 是否执行过 `gh auth login`。
3. `origin` 是否指向 GitHub 仓库。
4. tag 是否已经存在。
5. 当前版本号是否符合 `v1.2.3` 格式。

### 11.5 在线更新没有发现新版本

检查：

1. `latest.json` 是否能被访问。
2. `version` 是否大于当前安装版本。
3. `bundleZipUrl` 是否能下载。
4. `bundleZipSha256` 是否与 zip 文件匹配。
5. 是否被环境变量或注册表覆盖到了旧清单地址。

## 12. 最短发布流程

日常正式发布可以按下面流程：

```powershell
git status
powershell -ExecutionPolicy Bypass -File .\preflight.ps1 -Configuration Release -RequireGitHubCli
powershell -ExecutionPolicy Bypass -File .\release.ps1 -Version v1.0.4
```

发布完成后，到 GitHub Releases 页面确认资产：

```text
C_TOOL_2024.bundle.zip
C_TOOL_Setup.exe
latest.json
```

然后在一台已安装 AutoCAD 2024 的测试机上运行安装器，输入 `C_TOOL` 验证主面板，再抽查 `V_YYY`、`V_AAA`、`V_BBB`、`V_DDD`、`V_QQQ`。

