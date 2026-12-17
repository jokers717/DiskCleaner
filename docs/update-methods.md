# 磁盘清理器更新方式说明（v0.5.3）

这份文档说明 v0.5.3 的更新模块怎么用、维护者以后怎么发布新版本，以及怎样添加或切换更新源。

先说结论：**普通用户在设置页看到当前版本、GitHub 与夸克网盘两个固定更新链接、每个链接的复制/打开按钮、默认更新源选择、启动自动检查、检查更新和查看各版本更新内容**，原始更新源列表、输入框和“打开更新源配置”按钮已从普通界面移除。默认固定更新链接是 GitHub 仓库 `https://github.com/jokers717/DiskCleaner`，夸克网盘分享 `https://pan.quark.cn/s/f812c106b17f` 同时作为备用源启用；启动和手动检查都会同时检测两个链接。使用夸克来源且检测到本机夸克或夸克网盘客户端时，打开分享页会优先使用本地客户端。

---

## 一、现在的更新体验

当前版本是 **0.5.3**（文件版本 `0.5.3.0`，程序名 `磁盘清理器-v0.5.3.exe`）。

1. **启动自动检查**：程序默认开启“启动时自动检查 GitHub 和夸克网盘更新”。启动后在后台同时检查两个固定更新链接，并额外检查维护者通过 `settings.ini` 配置的自定义源（如有）；发现比当前版本更高的版本时，优先提示版本更高的来源，两个来源版本相同时使用默认更新源，随后弹出更新窗口。某一个来源失败不会影响另一个来源；全部失败时自动检查保持静默。设置页手动“检查更新”会显示两个来源各自的版本或错误信息。
2. **设置页双链接入口**：设置 → 版本与更新显示当前版本、默认更新源单选项，以及两个固定更新链接：
   - GitHub：`https://github.com/jokers717/DiskCleaner`
   - 夸克网盘：`https://pan.quark.cn/s/f812c106b17f`
   每个链接都提供“复制链接”“打开链接”按钮；页面还提供“启动时自动检查 GitHub 和夸克网盘更新”开关、“检查更新”按钮和“查看各版本更新内容”按钮，不再显示原始更新源列表或输入框。默认更新源可在 GitHub 与夸克网盘之间选择，离开设置页时自动保存；页面右上角提供“恢复默认设置”。旧版本默认的夸克链接会在第一次读取旧设置时自动迁移为 GitHub 默认。
3. **维护者配置更新源（不在普通界面）**：`settings.ini` 的 `UpdateSource` 可填默认更新源 id（如 `github-release`、`quark-main`）、夸克分享链接、GitHub 仓库/Release 链接、`update.json` 清单地址或 zip 直链；留空则使用 GitHub 默认。普通设置页的默认源选择会读写该字段。额外的自定义更新源会与两个固定源一起检查。支持的更新源类型和链接格式包括：
   - 夸克分享链接（如 `https://pan.quark.cn/s/f812c106b17f`）；
   - GitHub 仓库/Release 链接（如 `https://github.com/jokers717/DiskCleaner`、`https://github.com/jokers717/DiskCleaner/releases/tag/v0.5.3`，或简写 `jokers717/DiskCleaner`）；
   - `update.json` 清单地址（本地路径、HTTP/HTTPS）；
   - zip 直链/本地 zip（文件名里要带版本号）。
4. **发现新版本后的更新窗口**：窗口显示当前版本、新版本、所采用的更新源、更新说明，以及：
   - “稍后再说”；
   - GitHub 源以及更新清单/直链源可“立即更新”：下载 zip → 校验（GitHub 提供 digest 时校验 SHA256）→ 安全解压到程序目录的 `UpdateStaging\<版本>\payload` → 用户确认 → 程序退出、临时 PowerShell 更新器覆盖程序目录并重启；
   - 对夸克来源，程序会读取分享目录中文件名带版本号的 zip，取最高版本。若检测到本机夸克或夸克网盘客户端，更新窗口会提示并优先用本地客户端打开分享页，主按钮显示为“用<客户端>打开/更新”；客户端启动失败时回退默认浏览器。游客接口允许下载时仍可“立即更新”，否则提供“打开下载页”和“复制链接”，不强行下载。
5. **不破坏用户数据**：更新只覆盖程序文件；设置 `%LOCALAPPDATA%\DiskCleaner\settings.ini`、日志和清理备份不会被更新删除。更新失败时暂存目录内保留 `apply-update.log` 方便排查。

### 更新完成后的说明与夸克备用源的下载限制

更新完成后第一次启动会弹出该版本的更新内容，只需点击“我知道了”；设置页的“查看各版本更新内容”可以按版本查看全部记录。GitHub 仓库中的 Release 正文也会作为更新窗口的说明显示。

使用夸克备用源时，程序使用夸克分享的公开接口读取分享目录并解析 zip 文件名中的版本号，所以**检测新版本**在匿名状态下可用。但夸克可能拒绝游客下载非图片文件（当前测试环境返回“游客仅允许单张图片/需要登录”），此时更新窗口无法自动下载。若本机安装了夸克或夸克网盘客户端，会优先用本地客户端打开分享页；否则回退默认浏览器，需要登录后手动下载，也可以复制链接。
另外，夸克接口可能调整；如果将来公开接口失效，需要更新程序后才能恢复检测。程序不会保存或上传夸克账号；仓库也不包含夸克账号或自动上传功能。

---

## 二、维护者配置更新源：`update-sources.json` 与 `settings.ini`

程序目录（与 `磁盘清理器-v0.5.3.exe` 同级）包含 `update-sources.json`。普通设置页不再显示该文件的按钮或内容，维护者可直接编辑它来添加固定更新源，无需修改代码：

```json
{
  "sources": [
    {
      "id": "github-release",
      "name": "GitHub Releases",
      "type": "github_release",
      "url": "https://github.com/jokers717/DiskCleaner",
      "assetPattern": "*.zip",
      "enabled": true,
      "isDefault": true,
      "notes": "从 GitHub 仓库的最新 Release 中读取文件名包含版本号的 zip 更新包。"
    },
    {
      "id": "quark-main",
      "name": "夸克网盘",
      "type": "quark_share",
      "url": "https://pan.quark.cn/s/f812c106b17f",
      "assetPattern": "*.zip",
      "enabled": true,
      "isDefault": false,
      "notes": "备用更新源：把每个新版本的 zip 上传到这个分享文件夹即可。软件启动时会同时检测 GitHub 和夸克网盘，默认源可在设置页选择。"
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
| `enabled` | 是否启用；当前 GitHub 与夸克两个固定源都已启用 |
| `isDefault` | 配置文件中的默认源标记；普通用户可在设置页另行选择默认源 |
| `notes` | 维护者说明文字，不显示在普通设置界面 |

**更换 GitHub 固定链接的最简步骤**：把 `update-sources.json` 里的 `github-release` 的 `url` 换成你的仓库地址，并保持 `enabled` 为 `true`；`isDefault` 可保持为 `true`。保存后重启程序，再在设置页点“检查更新”验证。以后发 Release 时，上传一个文件名带版本号的 zip 附件即可；GitHub API 返回的附件带 `digest` 时会自动校验 SHA256，否则更新窗口会提示“未提供 SHA256，仅校验压缩包结构”。

**加其他固定链接**：复制一条记录，改 `id`、`name`、`type`、`url`、`enabled` 即可。`manifest` 适合自有静态网站上的 `update.json`；`direct_zip` 适合固定下载地址的 zip（文件名必须包含版本号，例如 `磁盘清理器-v0.5.0-win.zip`）。

维护者也可以直接在 `settings.ini` 的 `UpdateSource` 填入上述链接，程序会按链接形态自动识别类型：夸克链接 → `quark_share`；GitHub 链接或 `OWNER/REPO` → `github_release`；以 `.zip` 结尾 → `direct_zip`；其他 → `manifest`。该字段只用于维护配置，不显示在设置界面。

### 各类型行为对比

| 类型 | 版本号来源 | 是否需要 `update.json` | 自动下载 | 备注 |
| --- | --- | --- | --- | --- |
| `quark_share` | 分享目录中匹配 `assetPattern` 的 zip 文件名（可选子目录） | 不需要 | 视游客下载权限；可能只能打开分享页 | 备用源；适合只维护一个分享文件夹 |
| `github_release` | Release tag 或附件文件名 | 不需要 | 可以 | 默认源；需要公开仓库或可访问的 API |
| `manifest` | 清单 `version` 字段 | 需要 | 可以 | 需要 `packageUrl` 和 64 位 `sha256` |
| `direct_zip` | zip 文件名 | 不需要 | 可以 | 没有哈希校验（会提示）；必须能访问 zip |

---

## 三、发布新版本步骤（以 0.5.3 为例）

### 1. 修改版本号

需要同步修改：

1. `src\App\AppInfo.cs`：兜底版本 `new Version(0, 5, 2, 0)`（正式版本由程序集版本提供，但建议同步）。
2. `src\App\Properties\AssemblyInfo.cs`：
   - `AssemblyVersion("0.5.3.0")`
   - `AssemblyFileVersion("0.5.3.0")`
   - `AssemblyInformationalVersion("0.5.3")`
3. `src\App\DiskCleaner.App.csproj`：`<AssemblyName>磁盘清理器-v0.5.3</AssemblyName>`。
4. `src\App\update.json`：`version` 改为 `"0.5.3"`，`exeName` 改为 `"磁盘清理器-v0.5.3.exe"`。
5. `src\App\release-notes.json`：新增对应版本的更新说明（更新后弹窗和设置中的版本记录都读取它）。
6. 需要的话同步改 README/docs；`update-sources.json` 中的仓库链接一般不用改。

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

把以下 6 个文件放到 zip **根目录**：

```text
磁盘清理器-v0.5.3.exe
DiskCleaner.Core.dll
update.json
update-sources.json
release-notes.json
README.md
```

建议组成：

```powershell
$stage = '.\_publish'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Copy-Item '.\src\App\bin\Release\磁盘清理器-v0.5.3.exe' $stage
Copy-Item '.\src\App\bin\Release\DiskCleaner.Core.dll' $stage
Copy-Item '.\src\App\bin\Release\update.json' $stage
Copy-Item '.\src\App\bin\Release\update-sources.json' $stage
Copy-Item '.\src\App\bin\Release\release-notes.json' $stage
Copy-Item '.\README.md' $stage
Compress-Archive -Path "$stage\*" -DestinationPath '.\dist\磁盘清理器-v0.5.3-win.zip' -Force
Get-FileHash '.\dist\磁盘清理器-v0.5.3-win.zip' -Algorithm SHA256
```

不要放进 `docs\`、截图、`.pdb`、`debug.log`、`Backup\`、`UpdateStaging\`、旧版本 exe 或测试目录。

### 4. 放到更新源

- **GitHub 默认源（当前最简单）**：在仓库 `https://github.com/jokers717/DiskCleaner` 创建 Release，tag 与附件文件名带版本号（例如 `v0.5.3`、`DiskCleaner-v0.5.3-win.zip`）；新版本程序默认读取该仓库的最新 Release，用户端不需要改配置。
- **夸克备用源**：把 zip 上传到分享文件夹 `https://pan.quark.cn/s/f812c106b17f`（可在子文件夹中），文件名保留版本号，例如 `磁盘清理器-v0.5.3-win.zip`。`update-sources.json` 中 `quark-main` 已默认启用，启动和检查更新会自动检测；如需把它设为默认源，可在设置页选择“夸克网盘”并离开设置页自动保存。
- **更新清单（manifest）**：另写一份服务器/更新目录用的 `update.json`，填 `version`、`packageUrl`（zip 地址）、`sha256`、`exeName`、`notes`，放在可访问的本地目录/HTTP 位置；维护者通过 `settings.ini` 的 `UpdateSource` 指定该清单地址。
- **zip 直链**：把 zip 放到静态空间，链接需能直接访问，文件名必须带版本号；可在 `update-sources.json` 中配置 `direct_zip`。

### 5. 验证

1. 在设置页确认当前版本、GitHub 与夸克网盘两个固定链接、每行的“复制链接”“打开链接”按钮及默认更新源选项正常，且不出现原始更新源列表、输入框、“打开更新源配置”按钮或开发者向文字；
2. 用“检查更新”检查两个链接是否都被检测；若均为最新版本，界面显示“当前已是最新版本”并列出两个来源的版本；若某一个来源失败，应显示该来源错误但仍保留另一个来源结果；
3. 两个来源版本不同时，应优先弹出更高版本的更新窗口；版本相同时，应使用设置中选择的默认源。切换默认源后离开设置页会自动保存，重启后验证是否保持；
4. GitHub 或更新清单/直链源可“立即更新”；更新器会先解压到暂存目录，确认后覆盖并重启；
5. 从夸克来源打开更新窗口且本机已安装夸克或夸克网盘客户端时，应显示客户端提示和“用<客户端>打开/更新”按钮，点击后用客户端打开分享页；未安装时回退浏览器；
6. 夸克链接检查新版本是否识别；如果只能打开分享页，这是夸克的游客下载策略所致，不是版本检测失败；
7. 更新完成后第一次启动应显示对应版本（跨版本时包含中间版本）的更新说明，“查看各版本更新内容”可逐个查看；
8. 更新包内文件缺失、zip 名无版本号、清单 sha256 不等于实际哈希时会给出错误，不会覆盖旧版本。

---

## 四、清单（manifest）字段

`update.json` 至少包含：

```json
{
  "version": "0.5.3",
  "packageUrl": "磁盘清理器-v0.5.3-win.zip",
  "sha256": "把 ZIP 的 64 位十六进制 SHA256 粘贴到这里",
  "exeName": "磁盘清理器-v0.5.3.exe",
  "notes": "0.5.3：更新内容"
}
```

- `version`：新版本号，必须大于当前版本；
- `packageUrl`：zip 地址；相对路径按清单所在位置解析；HTTP 清单下可以使用相对 URL 或完整 URL；
- `sha256`：zip 的 SHA256，必须是 64 位十六进制；
- `exeName`：zip 根目录内新版 exe 文件名，默认 `磁盘清理器-v<版本>.exe`；
- `notes`：更新说明，可选。

> 夸克 / GitHub / 直链源不需要额外写 `update.json`；程序生成更新包信息。只有 `manifest` 源强制要求清单中给出 SHA256。夸克源没有哈希校验；更新包结构检查后若无法自动下载，会优先用本地夸克客户端打开分享页，未检测到客户端时回退浏览器手动下载。两个固定源都会参与检查和版本比较，`settings.ini` 中额外配置的自定义源也会一起检查。

## 五、安全与注意事项

- 更新清单/链接必须来自你信任的来源，优先使用 HTTPS；正式公开分发建议给 exe 做代码签名。
- 程序不发送遥测、不上传文件或使用记录。开启“自动检查更新”或手动检查时会向 GitHub 与夸克网盘两个固定更新链接（以及额外配置的自定义源）发起 HTTP 请求；可在设置中关闭自动检查。
- 不要在不可信或可被他人替换的分享文件夹/网页放更新包；夸克/直链/GitHub 源请配合 HTTPS。
- 已有一台旧版程序运行时，更新器等待旧进程退出后再覆盖；如果旧版程序被手动打开且没有退出，覆盖可能失败并记录到 `apply-update.log`。
- 若需要更多分发渠道，仍可同时使用 winget、GitHub Releases 或正式安装包；不建议同时运行两套更新器。
