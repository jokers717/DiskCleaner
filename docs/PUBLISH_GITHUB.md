# 发布到 GitHub 指南

仓库地址：<https://github.com/jokers717/DiskCleaner>

本指南说明以后如何更新源码、打包并发布新版本。

## 仓库内容约定

- 源码提交到 `main` 分支：`src/`、`docs/`、`README.md`、`.gitignore`。
- 不提交构建产物和压缩包：`bin/`、`obj/`、`dist/`、`*.zip`、`*.pdb`、`*.log` 已在 `.gitignore` 中忽略。
- 每个版本的发布包放在 GitHub 的 **Releases** 中，标签统一使用 `v版本号`，例如 `v0.5.3`。
- GitHub 会移除发布资产文件名中的非 ASCII 字符（中文会被直接删掉），所以 Releases 资产名使用 `DiskCleaner-v0.5.3-win.zip`，显示标签（label）可保留中文名 `磁盘清理器-v0.5.3-win.zip`。本地 `dist\` 里的压缩包仍使用中文文件名。
- 版本说明的唯一来源是 `src/App/release-notes.json`；`update.json` 用于应用内更新提示。

## 方式一：在 GitHub 网页发布（最简单）

1. 登录 GitHub，打开仓库 <https://github.com/jokers717/DiskCleaner>。
2. 点击右侧 **Releases** → **Draft a new release**。
3. **Choose a tag** 填 `v0.5.3`，选择 **Create new tag**，Target 选 `main`。
4. Release title 填 `磁盘清理器 v0.5.3`。
5. 说明文字可从 `src/App/release-notes.json` 中对应版本复制，整理成条目即可。
6. 先把压缩包复制一份改成 ASCII 文件名（例如 `dist\DiskCleaner-v0.5.3-win.zip`），再拖到附件区域上传；直接上传中文文件名会被 GitHub 去掉“磁盘清理器”部分。
7. 点击 **Publish release**。

以后发版流程：修改代码 → 修改 `AppInfo`/`AssemblyInfo`/`update.json`/`release-notes.json` 的版本号与说明 → 重新构建 → 打包到 `dist\` → 网页创建 Release 并上传 zip。

## 方式二：使用 Git 和 GitHub CLI

电脑能正常访问 GitHub 时，这是最省事的方式。

1. 安装 Git for Windows 和 GitHub CLI（`winget install Git.Git`、`winget install GitHub.cli`）。
2. 首次登录：`gh auth login`，按提示在浏览器登录。
3. 克隆仓库：

   ```powershell
   git clone https://github.com/jokers717/DiskCleaner.git
   ```

4. 修改代码后提交并推送：

   ```powershell
   git add .
   git commit -m "v0.5.3: 更新内容"
   git push origin main
   ```

5. 创建标签并推送：

   ```powershell
   git tag v0.5.3
   git push origin v0.5.3
   ```

6. 创建 Release 并上传压缩包（附件名必须为 ASCII）：

   ```powershell
   gh release create v0.5.3 "dist\DiskCleaner-v0.5.3-win.zip" `
     --title "磁盘清理器 v0.5.3" `
     --notes-file "dist\release-notes-v0.5.3.md"
   ```

   `--notes-file` 可以先用 `release-notes.json` 中该版本的 `summary` 和 `items` 写成 Markdown。
   也可以在 `gh release upload` 中用 `文件路径#中文显示名` 给资产设置 label。

## 方式三：无法打开 github.com 网页时，用 API 发布 Release

只要 `api.github.com` 和 `uploads.github.com` 能访问，就可以用 PowerShell 直接发布。先在 GitHub 创建 Classic Token，勾选 `repo`，把 Token 只保存在本机环境变量中，不要写进仓库。

```powershell
$env:GITHUB_TOKEN = '在这里填你的Token'
$owner = 'jokers717'
$repo = 'DiskCleaner'
$tag = 'v0.5.3'
$assetFile = 'DiskCleaner-v0.5.3-win.zip'
$assetLabel = '磁盘清理器-v0.5.3-win.zip'
$zip = 'D:\apps\deepsekk工作区\DiskCleaner\dist\磁盘清理器-v0.5.3-win.zip'
$notes = @"
## 更新内容
- 第一条
- 第二条
"@

$headers = @{
    Authorization = "Bearer $env:GITHUB_TOKEN"
    'User-Agent' = 'DiskCleaner-release'
    Accept = 'application/vnd.github+json'
}

$payload = @{
    tag_name = $tag
    target_commitish = 'main'
    name = "磁盘清理器 $tag"
    body = $notes
    draft = $false
    prerelease = $false
} | ConvertTo-Json -Depth 4

$release = Invoke-RestMethod -Method Post `
    -Uri "https://api.github.com/repos/$owner/$repo/releases" `
    -Headers $headers -ContentType 'application/json; charset=utf-8' `
    -Body ([Text.Encoding]::UTF8.GetBytes($payload))

$asset = Invoke-RestMethod -Method Post `
    -Uri "https://uploads.github.com/repos/$owner/$repo/releases/$($release.id)/assets?name=$assetFile" `
    -Headers $headers -ContentType 'application/zip' -InFile $zip

# 可选：给资产设置中文显示标签（底层文件名仍为 ASCII）
$labelPayload = @{ name = $assetFile; label = $assetLabel } | ConvertTo-Json
Invoke-RestMethod -Method Patch `
    -Uri "https://api.github.com/repos/$owner/$repo/releases/assets/$($asset.id)" `
    -Headers $headers -ContentType 'application/json; charset=utf-8' `
    -Body ([Text.Encoding]::UTF8.GetBytes($labelPayload))
```

注意：API 方式创建 Release 会自动在 `main` 的最新提交上创建 `v0.5.3` 标签，因此上传压缩包前要先把新版本源码推送到 `main`。更新源码仍可使用方式一的网页上传，或安装 Git 后按方式二推送。
`name` 查询参数必须使用 ASCII 文件名（如 `DiskCleaner-v0.5.3-win.zip`），中文文件名只能通过 `label` 字段设置。

## 更新本地发布信息

每次发版时保持这些位置一致：

| 文件 | 修改内容 |
| --- | --- |
| `src/App/AppInfo.cs` | 当前版本号 |
| `src/App/Properties/AssemblyInfo.cs` | 程序集版本、文件版本、产品版本 |
| `src/App/DiskCleaner.App.csproj` | 输出 exe 名称中的版本号 |
| `src/App/update.json` | 最新版本号、exe 文件名、更新提示 |
| `src/App/release-notes.json` | 在顶部增加新版本的更新说明 |

构建、测试命令见仓库根目录 `README.md` 的“开发与构建”章节。

## Token 安全

- Token 只保存在本机环境变量或密码管理器中，不要写进源码、README、提交历史或截图。
- 发布完成后建议在 GitHub 撤销旧 Token，需要时重新生成。
- 不要使用账号密码代替 Token；GitHub API 不接受密码登录。
