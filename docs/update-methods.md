# 磁盘清理器更新方式说明（v0.5.0）

这份文档说明 v0.5.0 的更新模块怎么用、维护者以后怎么发布新版本，以及怎样添加或切换更新源。

先说结论：**普通用户在设置页只会看到固定的更新分享页、复制/打开链接、启动自动检查和检查更新**，更新源列表、输入框和“打开更新源配置”按钮已从普通界面移除。维护者仍可通过程序目录下的 `update-sources.json` 或 `settings.ini` 的 `UpdateSource` 字段使用多更新源；默认固定源仍是夸克网盘分享文件夹，同时支持 GitHub Releases、更新清单 `update.json` 和 zip 直链。检测到本机夸克或夸克网盘客户端时，打开更新分享页会优先使用本地客户端。

---

## 一、现在的更新体验

当前版本是 **0.5.0**（文件版本 `0.5.0.0`，程序名 `磁盘清理器-v0.5.0.exe`）。

1. **启动自动检查**：程序默认开启“启动时自动检查更新”。启动后在后台读取当前默认更新源；发现比当前版本更高的版本时，弹出更新窗口。自动检查失败保持静默，不打扰日常使用；设置页的手动“检查更新”会显示具体错误。
2. **设置页固定分享页入口**：设置 → 版本与更新只显示当前版本和固定分享页。默认夸克分享页为：
   `https://pan.quark.cn/s/f812c106b17f`
   页面提供“复制分享链接”“打开分享页”按钮、“启动时自动检查更新”开关和“检查更新”按钮，不再显示更新源列表或输入框。
3. **维护者配置更新源（不在普通界面）**：`settings.ini` 的 `UpdateSource` 可填更新源 id（如 `quark-main`、`github-release`）、夸克分享链接、GitHub 仓库/Release 链接、`update.json` 清单地址或 zip 直链；留空则使用 `update-sources.json` 中启用的默认源。支持的更新源类型和链接格式包括：
   - 夸克分享链接（如 `https://pan.quark.cn/s/f812c106b17f`）；
   - GitHub 仓库/Release 链接（如 `https://github.com/OWNER/REPO`、`https://github.com/OWNER/REPO/releases/tag/v0.5.0`，或简写 `OWNER/REPO`）；
   - `update.json` 清单地址（本地路径、HTTP/HTTPS）；
   - zip 直链/本地 zip（文件名里要带版本号）。
4. **发现新版本后的更新窗口**：窗口显示当前版本、新版本、更新说明，以及：
   - “稍后再说”；
   - 对 GitHub / 更新清单 / 直链源，可“立即更新”：下载 zip → 校验 → 安全解压到程序目录的 `UpdateStaging\<版本>\payload` → 用户确认 → 程序退出、临时 PowerShell 更新器覆盖程序目录并重启；
   - 对夸克源，程序会读取分享目录中文件名带版本号的 zip，取最高版本。若检测到本机夸克或夸克网盘客户端，更新窗口会提示并优先用本地客户端打开分享页，主按钮显示为“用<客户端>打开/更新”；客户端启动失败时回退默认浏览器。游客接口允许下载时仍可“立即更新”，否则提供“打开下载页”和“复制链接”，不强行下载。
5. **不破坏用户数据**：更新只覆盖程序文件；设置 `%LOCALAPPDATA%\DiskCleaner\settings.ini`、日志和清理备份不会被更新删除。更新失败时暂存目录内保留 `apply-update.log` 方便排查。

### 夸克网盘的限制（重要）

程序使用夸克分享的公开接口读取分享目录并解析 zip 文件名中的版本号，所以**检测新版本**在匿名状态下可用。但夸克可能拒绝游客下载非图片文件（当前测试环境返回“游客仅允许单张图片/需要登录”），此时更新窗口无法自动下载。若本机安装了夸克或夸克网盘客户端，会优先用本地客户端打开分享页；否则回退默认浏览器，需要登录后手动下载，也可以复制链接。
另外，夸克接口可能调整；如果将来公开接口失效，需要更新程序后才能恢复检测。程序不会保存或上传夸克账号；仓库也不包含夸克账号或自动上传功能。

---

## 二、维护者配置更新源：`update-sources.json` 与 `settings.ini`

程序目录（与 `磁盘清理器-v0.5.0.exe` 同级）包含 `update-sources.json`。普通设置页不再显示该文件的按钮或内容，维护者可直接编辑它来添加固定更新源，无需修改代码：

```json
{
  "sources": [
    {
      "id": "quark-main",
      "name": "夸克网盘（默认）",
      "type": "quark_share",
      "url": "https://pan.quark.cn/s/f812c106b17f",
      "assetPattern": "*.zip",
      "enabled": true,
      "isDefault": true,
      "notes": "把每个新版本的 zip 上传到这个分享文件夹即可。"
    },
    {
      "id": "github-release",
      "name": "GitHub Releases",
      "type": "github_release",
      "url": "https://github.com/OWNER/REPO",
      "assetPattern": "*.zip",
      "enabled": false,
      "isDefault": false,
      "notes": "把 OWNER/REPO 换成你的仓库，再把 enabled 改为 true。"
    }
  ]
}
```

字段说明：

| 字段 | 含义 |
| --- | --- |
| `id` | 源唯一标识，可自定；`settings.ini` 的 `UpdateSource` 可用这个 id 选择当前源 |
| `name` | 更新窗口等提示中显示的名称 |
| `type` | 更新源类型：`quark_share`、`github_release`、`manifest`、`direct_zip` |
| `url` | 链接；夸克分享链接、GitHub 仓库/Release 链接、`update.json` 地址或 zip 地址 |
| `assetPattern` | 附件名通配符（夸克/GitHub 用），默认 `*.zip` |
| `enabled` | 是否启用；占位源可先设为 `false` |
| `isDefault` | 是否默认源；建议只保留一个为 true |
| `notes` | 维护者说明文字，不显示在普通设置界面 |

**加 GitHub 固定链接的最简步骤**：把 `update-sources.json` 里的 `OWNER/REPO` 换成你的仓库地址，把 `enabled` 改为 `true`（可把 `isDefault` 设为 `true`），再在 `settings.ini` 中把 `UpdateSource` 设为该源 id（例如 `github-release`），或把它设为默认源后留空。保存后重启程序，再在设置页点“检查更新”验证。以后发 Release 时，上传一个文件名带版本号的 zip 附件即可；GitHub API 返回的附件带 `digest` 时会自动校验 SHA256，否则更新窗口会提示“未提供 SHA256，仅校验压缩包结构”。

**加其他固定链接**：复制一条记录，改 `id`、`name`、`type`、`url`、`enabled` 即可。`manifest` 适合自有静态网站上的 `update.json`；`direct_zip` 适合固定下载地址的 zip（文件名必须包含版本号，例如 `磁盘清理器-v0.5.0-win.zip`）。

维护者也可以直接在 `settings.ini` 的 `UpdateSource` 填入上述链接，程序会按链接形态自动识别类型：夸克链接 → `quark_share`；GitHub 链接或 `OWNER/REPO` → `github_release`；以 `.zip` 结尾 → `direct_zip`；其他 → `manifest`。该字段只用于维护配置，不显示在设置界面。

### 各类型行为对比

| 类型 | 版本号来源 | 是否需要 `update.json` | 自动下载 | 备注 |
| --- | --- | --- | --- | --- |
| `quark_share` | 分享目录中匹配 `assetPattern` 的 zip 文件名（可选子目录） | 不需要 | 视游客下载权限；可能只能打开分享页 | 默认源；适合只维护一个分享文件夹 |
| `github_release` | Release tag 或附件文件名 | 不需要 | 可以 | 默认停用占位记录；需要公开仓库或可访问的 API |
| `manifest` | 清单 `version` 字段 | 需要 | 可以 | 需要 `packageUrl` 和 64 位 `sha256` |
| `direct_zip` | zip 文件名 | 不需要 | 可以 | 没有哈希校验（会提示）；必须能访问 zip |

---

## 三、发布新版本步骤（以 0.5.0 为例）

### 1. 修改版本号

需要同步修改：

1. `src\App\AppInfo.cs`：兜底版本 `new Version(5, 0, 0, 0)`（正式版本由程序集版本提供，但建议同步）。
2. `src\App\Properties\AssemblyInfo.cs`：
   - `AssemblyVersion("0.5.0.0")`
   - `AssemblyFileVersion("0.5.0.0")`
   - `AssemblyInformationalVersion("0.5.0")`
3. `src\App\DiskCleaner.App.csproj`：`<AssemblyName>磁盘清理器-v0.5.0</AssemblyName>`。
4. `src\App\update.json`：`version` 改为 `"0.5.0"`，`exeName` 改为 `"磁盘清理器-v0.5.0.exe"`。
5. 需要的话同步改 README/docs；`update-sources.json` 中的链接一般不用改。

版本号必须比用户当前版本高（例如当前 0.4.0 → 0.5.0 或 1.0.0）。程序比较版本号，不只看日期。

### 2. 编译和运行测试

```powershell
$msb = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"

& $msb .\src\Core\DiskCleaner.Core.csproj /t:Rebuild /p:Configuration=Release
& $msb .\src\Tests\DiskCleaner.Tests.csproj /t:Rebuild /p:Configuration=Release
& $msb .\src\App\DiskCleaner.App.csproj /t:Rebuild /p:Configuration=Release

.\src\Tests\bin\Release\DiskCleaner.Tests.exe
```

### 3. 制作更新包 zip

发布前先把旧版本成品归档到源码树的独立目录，不要直接用新包替换旧包：

```powershell
New-Item -ItemType Directory -Path '.\src\App\bin\v0.4.0' -Force | Out-Null
Move-Item '.\dist\磁盘清理器-v0.4.0-win.zip' '.\src\App\bin\v0.4.0\磁盘清理器-v0.4.0-win.zip'
```

以后每版同理：先把上一版 zip 移入 `src\App\bin\v旧版本号\`，再在 `dist\` 根目录放置当前版本包；不要覆盖或删除历史版本。`v0.4.0` 归档应保留该版本发布时的 README、exe、Core DLL 和两个 JSON 文件。

把以下 5 个文件放到 zip **根目录**：

```text
磁盘清理器-v0.5.0.exe
DiskCleaner.Core.dll
update.json
update-sources.json
README.md
```

建议组成：

```powershell
$stage = '.\_publish'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item '.\src\App\bin\Release\磁盘清理器-v0.5.0.exe' $stage
Copy-Item '.\src\App\bin\Release\DiskCleaner.Core.dll' $stage
Copy-Item '.\src\App\bin\Release\update.json' $stage
Copy-Item '.\src\App\bin\Release\update-sources.json' $stage
Copy-Item '.\README.md' $stage
Compress-Archive -Path "$stage\*" -DestinationPath '.\dist\磁盘清理器-v0.5.0-win.zip' -Force
Get-FileHash '.\dist\磁盘清理器-v0.5.0-win.zip' -Algorithm SHA256
```

不要放进 `docs\`、截图、`.pdb`、`debug.log`、`Backup\`、`UpdateStaging\`、旧版本 exe 或测试目录。

### 4. 放到更新源

- **夸克默认源（当前最简单）**：把 zip 上传到分享文件夹 `https://pan.quark.cn/s/f812c106b17f`（可在子文件夹中），文件名保留版本号，例如 `磁盘清理器-v0.5.0-win.zip`。程序会按文件名里的版本号选最大的一个；用户端的自动检查不需要改配置。
- **GitHub**：创建 Release，tag 与附件文件名带版本号（例如 `v0.5.0`、`磁盘清理器-v0.5.0-win.zip`）。在 `update-sources.json` 的 GitHub 记录中把 `url` 改为仓库/Release 地址并启用，再把 `settings.ini` 的 `UpdateSource` 设为该源的 id 或链接。
- **更新清单（manifest）**：另写一份服务器/更新目录用的 `update.json`，填 `version`、`packageUrl`（zip 地址）、`sha256`、`exeName`、`notes`，放在可访问的本地目录/HTTP 位置；维护者通过 `settings.ini` 的 `UpdateSource` 指定该清单地址。
- **zip 直链**：把 zip 放到静态空间，链接需能直接访问，文件名必须带版本号；可在 `update-sources.json` 中配置 `direct_zip`。

### 5. 验证

1. 在设置页确认当前版本和固定分享页正常，且不出现更新源列表、输入框、“打开更新源配置”按钮或开发者向文字；
2. 用“检查更新”检查新版本是否被发现；若版本相同，界面显示“当前已是最新版本”；
3. 若本机已安装夸克或夸克网盘客户端，更新窗口应显示客户端提示和“用<客户端>打开/更新”按钮，点击后用客户端打开分享页；未安装时回退浏览器；
4. 对 GitHub/清单/直链源，实测“立即更新”；更新器会先解压到暂存目录，确认后覆盖并重启；
5. 夸克源检查新版本是否识别；如果只能打开分享页，这是夸克的游客下载策略所致，不是版本检测失败；
6. 更新包内文件缺失、zip 名无版本号、清单 sha256 不等于实际哈希时会给出错误，不会覆盖旧版本。

---

## 四、清单（manifest）字段

`update.json` 至少包含：

```json
{
  "version": "0.5.0",
  "packageUrl": "磁盘清理器-v0.5.0-win.zip",
  "sha256": "把 ZIP 的 64 位十六进制 SHA256 粘贴到这里",
  "exeName": "磁盘清理器-v0.5.0.exe",
  "notes": "0.5.0：修复内容"
}
```

- `version`：新版本号，必须大于当前版本；
- `packageUrl`：zip 地址；相对路径按清单所在位置解析；HTTP 清单下可以使用相对 URL 或完整 URL；
- `sha256`：zip 的 SHA256，必须是 64 位十六进制；
- `exeName`：zip 根目录内新版 exe 文件名，默认 `磁盘清理器-v<版本>.exe`；
- `notes`：更新说明，可选。

> 夸克 / GitHub / 直链源不需要额外写 `update.json`；程序生成更新包信息。只有 `manifest` 源强制要求清单中给出 SHA256。夸克源没有哈希校验；更新包结构检查后若无法自动下载，会优先用本地夸克客户端打开分享页，未检测到客户端时回退浏览器手动下载。

## 五、安全与注意事项

- 更新清单/链接必须来自你信任的来源，优先使用 HTTPS；正式公开分发建议给 exe 做代码签名。
- 程序不发送遥测、不上传文件或使用记录。开启“自动检查更新”或手动检查时会向当前更新源发起 HTTP 请求；可在设置中关闭自动检查。
- 不要在不可信或可被他人替换的分享文件夹/网页放更新包；夸克/直链/GitHub 源请配合 HTTPS。
- 已有一台旧版程序运行时，更新器等待旧进程退出后再覆盖；如果旧版程序被手动打开且没有退出，覆盖可能失败并记录到 `apply-update.log`。
- 若需要更多分发渠道，仍可同时使用 winget、GitHub Releases 或正式安装包；不建议同时运行两套更新器。
