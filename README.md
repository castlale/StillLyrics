# StillLyrics

A compact Spotify lyrics display for Windows with playback controls, optional local listening history and WeChat notification cues.

[Download for Windows x64](https://github.com/castlale/StillLyrics/releases/latest)

Extract the ZIP and run `LaunchStillLyrics.cmd` for the notification edition, or run `StillLyrics.exe` for portable use. Panels and exports use native Windows rendering. Video encoding uses Windows Media Foundation. Right-click the island or tray icon and select **听歌统计…** to open listening stats. Recording is off by default. Choose **… → 开始记录** to enable recording or **… → 导入 Spotify 历史…** to import your Spotify history. Listening records stay on this PC.

In **1.7.0**, point at the island and hold **Shift**. Click the four-corner icon immediately to the left of the speaker to open fullscreen lyrics. Click or drag the timeline to seek and press **Esc** to return to the island. The island and tray menus also offer **全屏歌词**.

Open **听歌报告** to view your monthly, quarterly or yearly listening report. Hourly charts group each play by the local time it ended.

You can also export a monthly, quarterly or yearly story, recap or analysis as a 1200 × 1920 PNG, or save a story as a 10-second silent video. Track and artist names are shown by default. You can hide them before exporting. Choose **保存横图** for the original 2160 × 864 landscape summary.

<details>
<summary>简体中文</summary>

# 定格词岛 · StillLyrics

在 Windows 桌面顶部跟着 Spotify 看歌词。平时词岛紧凑显示当前句，鼠标停在岛上任意位置时，按住 Shift 就会展开播放控件。点击扬声器左边的四角图标可看全屏歌词。微信在后台闪烁时，词岛会暂时变成一张绿色提醒卡，点一下就能打开微信。

[下载 Windows 版](https://github.com/castlale/StillLyrics/releases/latest) · [反馈问题](https://github.com/castlale/StillLyrics/issues) · [MIT 许可证](LICENSE)

## 快速开始

发布包适用于 **Windows 11 x64，系统内部版本 22621 或更高**。歌词功能配合 Windows 版 Spotify 使用，微信提醒配合桌面微信使用。

1. 取得 Windows x64 发布包。如已运行旧版，先在其托盘菜单选择「退出定格词岛」。
2. 完整解压 ZIP，双击 `LaunchStillLyrics.cmd`。使用免安装版时直接运行包内的 `StillLyrics.exe`。首次安装未签名的 MSIX 时，Windows 会请求管理员权限。如果 PowerShell 提示下载的脚本未签名，可在核对下载来源后，打开 ZIP 的「属性」，勾选「解除锁定」，再重新解压。
3. 在 Spotify 播放一首歌。右键词岛或托盘图标可打开菜单；想先看微信提醒效果，可选「微信提醒 → 试播一条提醒」。

## 1.7.0 更新

- 全屏入口平时隐藏。鼠标移到词岛上，按住 **Shift** 并点击扬声器左边的四角图标。关闭播放控件时，可右键词岛或托盘图标选择「全屏歌词」。
- 全屏左侧显示封面、黑胶、歌名和进度，右侧滚动歌词。竖屏时歌词移到下方。播放时专辑色缓慢流动，暂停后唱片和背景渐停。关闭「歌词显示 → 歌词换句动效」或系统动画可停用这些动效。
- 全屏里直接点击或拖动进度条，松开后跳转。有时间轴时沿途预览歌词。拖动中按 Esc 取消，平时按 Esc、F11 或点击右上角的收起图标返回词岛。空格切换播放与暂停。

## 1.6.2 更新

Spotify 暂时缺少专辑名时，词岛会用上次播放时保存的专辑信息复核离线歌词。即使播放器显示的时长比词库短几秒，已匹配的版本也能继续使用。如果多个专辑都符合条件，词岛会跳过这次离线匹配。Windows 随后提供不同的专辑名时，词岛会重新查找。在线匹配的时长限制保持不变。

## 1.6.1 更新

- 拖动窗口靠近屏幕顶部或两侧时，如果 Windows 贴靠栏与词岛重叠，词岛会滑动收起，贴靠栏消失后回弹。开启系统减少动态效果时直接切换。
- 修复听歌报告的按钮和复选框上残留年份、歌名的问题。
- 移除「一天的轮廓」独立窗口。报告保留「音乐故事」「听歌回顾」「深入分析」三个页签，原有时段图和导出功能继续可用。

## 歌词与播放

**1.4.4** 改进中英文歌名连写时的匹配。原名未命中时，词岛会尝试用中文主标题搜索。若播放器和词库的专辑名都对应这首单曲，且歌手名单完全一致，可以接受只列中文名或带中文副标题的同步歌词。此项补查要求录音时长最多短 6 秒或长 12 秒，末句不能超出播放时长 2 秒。遇到伴奏、合唱版、粤语版等标记时跳过该候选。

**1.4.3** 改进了综艺现场版的歌词匹配。曲名都标注 Live，且节目、年份或季别信息、期数和主唱一致时，可以识别「第6期 (Live)」与「第六期」这样的写法。Spotify 只提供主唱时，可考虑词库中多列一位合作歌手的版本。此项补查只接受比播放时长短至多 2 秒或长至多 12 秒的录音，末句不能超出播放时长 2 秒。仍按播放器进度换行，重播优先读离线库。

**1.4.1** 新增 [AMLL Hub](https://amllhub.bikonoo.com/docs/api-native) 和 [Unison](https://github.com/better-lyrics/unison) 补查。离线库仍然优先。原有在线来源找不到可用的同步歌词时，词岛会并行补查，最多再等 5 秒。可以在「歌词诊断…」中分别查看两个来源的结果。

- 按歌名补查时，AMLL Hub 收到查询歌名和候选记录编号。自动匹配核对 Spotify 曲目 ID，或核对歌名、完整歌手和专辑。词库未提供录音时长时，版本列表会标明时长未知。另有一条逐字补查路径，按网易云录音 ID 查逐字文件遇到网络错误时，词岛会在原有 3 秒期限内向 Hub 查询同一个录音 ID，已拿到的逐行歌词照常显示。
- Unison 收到查询歌名、主唱和曲目时长。匹配后在前奏或尾奏的空白处显示「Lyrics from Unison」与投稿者，可分别点击。启用悬停隐藏时按住 Shift 操作，也可以从「这首歌」打开两条链接。重新匹配时会尝试用已缓存的版本标识验证内容。
- QQ 音乐、酷狗保留本地导入。已有可用的 LRC、YRC 或 TTML 文件时，打开「这首歌 → 选择并记住歌词版本…」导入。没有接入这两个平台的在线取词，也不直接读取 QRC、KRC。

**1.3.5.4** 修复了部分演唱版在 Spotify 最小化后只显示“纯音乐，请欣赏”的问题。词岛会跳过在线词库和旧缓存中只有这条提示的版本，继续查找同步歌词。Spotify 展开时，词岛也会核对 Windows 播放信息来补全专辑名。无需清空离线库。

**1.3.5.3** 在播放控件展开时显示扬声器。默认按住 Shift 移入词岛，关闭悬停隐藏后也可以移到左侧音波上展开。

- 点扬声器后拖动下缘刻度，松开、移出或点到别处会自动回收。这里调节 Windows 混音器里的本机 Spotify 会话。系统总音量、其他程序和手机音量保持不变。若未找到会话，请先在本机播放。
- 音量调节无需 Spotify 开发者授权。此版本已移除歌单收藏功能，不再读取旧版的歌单授权文件。

**1.3.4** 改进了 Spotify 最小化后的歌词匹配。找到完整同步歌词后，词岛按播放进度换行，避免卡在上一首。毛玻璃下的文字取消了黑白描边，背景会在对比度不足时自动变暗或变亮。

贴顶时，词岛从黑色过渡到专辑色。收起和滑回时，渐变贴在屏幕顶边。发布版使用单行紧凑布局。

| 想做什么 | 在哪里操作 |
| --- | --- |
| 切回 Spotify 桌面端 | 按住 Shift，左键点击词岛右侧的专辑封面，松开鼠标后再松开 Shift。即使关闭「鼠标移入时隐藏」也需要按 Shift。封面可在「词岛外观 → 右侧歌曲封面」中开启。此操作只唤起客户端，不会切歌。 |
| 全屏看歌词 | 在词岛上按住 Shift，点扬声器左边的四角图标。也可右键选择「全屏歌词」。全屏内拖动进度条无需 Shift，按 Esc 返回。 |
| 鼠标移入时让词岛避开 | 在「词岛行为」开启「鼠标移入时隐藏」。顶部停靠时，词岛向上滑出屏幕，鼠标离开后从顶边滑回。自由摆放时以词岛自身上沿为界。 |
| 把词岛移到另一块屏幕 | 右键词岛或托盘图标，打开「切换显示器」。勾选项是词岛所在的屏幕。选择后立即移动，下次启动会恢复到所选屏幕。 |
| 跟随封面换色 | 在「词岛外观」开启「跟随 Spotify 封面主色 · 自动黑白字」。同时开启「毛玻璃 · 透出后方窗口」时，紧凑岛中央透出柔化的后窗，两肩产生轻微折射，歌词按合成背景的对比度选用黑字或白字。 |
| 调整玻璃强度 | 在「词岛外观 → 玻璃强度」拖动「中央透景」和「两侧折射」。词岛实时预览，关闭调节窗口后记住数值。背景明暗相差较大时，自动校正会影响实际透景效果，滑块数值保持不变。 |
| 优先用逐字版本 | 打开「歌词显示 → 逐字歌词优先」。自动匹配时有逐字版本就优先显示，没找到时仍可用 Spotify 实时歌词。手动固定版本优先级最高。 |
| 看逐字高亮 | 在「歌词显示」开启「按词源时间逐字高亮」。紧凑模式强调已唱到的字，只有逐行时间时整句使用主文字色。 |
| 阅读长句 | 较长的句子按短语翻页。逐字歌词跟随词时间，逐行歌词按句内进度估算。按住 Shift 展开控件会保留当前演唱位置。 |
| 切歌或暂停 | 开启「鼠标移入时隐藏」时，鼠标停在岛上任意位置，按住 Shift 即可显示控件。保持按住再移向左侧，点击上一首、播放／暂停或下一首。松开 Shift 即可点击背后的窗口。关闭悬停隐藏后可直接操作。 |
| 跳到歌曲的某个时间 | 开启「鼠标移入时隐藏」时，直接移入刻度可以点击后面的窗口；要调进度，按住 Shift 让刻度出现，再点按或拖动。关闭悬停隐藏时可直接拖动。手机播放时，让电脑版 Spotify 通过 Spotify Connect 控制该手机。 |
| 排除错版 | 「这首歌 → 排除此版本」会为当前录音记住排除记录。「撤销上次排除」按最近一次操作撤销。 |
| 指定版本 | 「这首歌 → 选择并记住歌词版本…」可以输入别名，或粘贴 Spotify 曲目链接、URI 或 ID。也可单独导入 LRC、YRC 或 TTML。 |
| 回听与校时 | 「这首歌 → 回听这一句」回到当前句句首。要校准，先在目标句打开菜单，听到它开始时点击「歌词时间 → 用此刻校准句首」。仍可每次调整 0.25 秒或恢复原时间。 |
| 排查切歌和歌词问题 | 右键托盘图标 →「歌词诊断…」。可查看当前曲目、播放数据来源、最近成功读取的时间、各词库查询结果和重试倒计时。「玻璃处理」显示取样路径、每秒实际绘制的新背景帧数和最近一次处理耗时。 |

玻璃背景静止约 0.65 秒后切回低频探测。在超过 60 Hz 的显示器上，单个不透明窗口覆盖整个取样区且画面比对通过时，词岛直接读取该窗口对应的小块区域，诊断中显示「窗口」。多个窗口交叠、画面不符或窗口不支持时会使用 Windows 合成画面，显示「合成」。背景静止时新帧数可以降到 0。取样仅在本机内存处理，不保存背景图像。屏幕刷新率、背景程序更新速度和取样路径都会影响实际帧数。

## 听歌统计与报告

右键词岛或托盘图标，打开「听歌统计…」。选择今天、近 7 天、近 30 天、今年或全部，查看听歌天数、累计时长、播放次数、歌曲和艺人。歌曲榜与艺人榜按累计时长排列，明细按播放结束时间倒序排列。

将鼠标移到柱形图上查看对应时间，单击锁定，使用左右方向键移动，按 Esc 返回峰值。选择「保存横图」可导出 2160 × 864 PNG，包含日期、摘要和时长分布，不含曲名及艺人姓名。横图中月亮外圈从正上方开始，按时间顺序将时长画成一圈刻度。听得越久，线越长。

选择「听歌报告」，在顶部切换月报、季报或年报并选择时段。左侧可切换三种作品，右侧可滚动查看本机解读、榜首、明细和统计说明。右上角刷新后重新读取本机历史。尚未结束的周期会标明截止日期。跨期比较取两期从第一天开始的相同天数，排除未结束的今天。没有记录的月份不推断为零播放。歌曲按歌名和艺人署名原文分组。

报告按播放结束时所在的本地小时统计收听时长。例如一首歌从 19:59 听到 20:03，四分钟都计入 20 点。

- 「音乐故事」按周期选出代表曲，也能从本期时长前 50 首中自选。故事支持播放、暂停、拖动进度条、重播，系统要求减少动态效果时默认停在完整画面。保存 PNG 时始终使用完整画面。
- 「听歌回顾」展示时段、日历和排行。「深入分析」解释跨天重听、共同曲目和同期变化。三种页面都能保存 1200 × 1920 PNG。歌曲和艺人默认显示，导出前可取消勾选。故事还可隐藏具体日期。右侧本机详情仍保留名称。
- 在「音乐故事」点「导出短片」，生成完成后选择保存位置，也可以中途取消。短片为 750 × 1200、24 帧/秒、10 秒的无声 H.264 MP4。缺少 Windows Media Foundation 或 H.264 编码器时仍可保存图片。短片在本机生成，不读取或录制 Spotify 音频。

首次使用默认关闭记录。通过右上角「…」开始或暂停记录、导入历史或清空数据。关闭统计窗口后仍会继续记录，退出词岛后停止。暂停记录保留已有数据。

听歌统计、听歌报告、歌词诊断、歌词版本选择和玻璃强度都使用 Windows Forms。窗口按钮已并入顶部，拖动顶部空白区域即可移动窗口。统计图、报告作品和动画由 GDI+ 在本机绘制，预览与导出共用绘制代码，无需安装 WebView2 或附带浏览器 DLL。

- 计时跟随词岛读到的 Spotify 播放状态和进度，按本机时区的播放结束日期归类，按曲名与主艺人汇总。统计次数指记录到正时长的播放，暂停恢复沿用同一条。时长是采样估计，短暂试听、拖动、源切换与系统休眠会造成误差。手机单独播放且电脑未同步时无法记录。
- 点「… → 导入 Spotify 历史…」，选择解压后的 `StreamingHistory_music_*.json` 或扩展音频播放历史 JSON，可多选。单文件上限 32 MiB，每批最多 128 个文件、128 MiB、30 万条。仅导入有效的音乐记录，忽略零时长和播客。反复导入同一份数据不会重复累计。匹配到的重叠播放采用 Spotify 时长，分钟精度、不同语言的曲名和密集重播可能影响匹配。
- 统计保存在 `%LOCALAPPDATA%\StillLyrics\ListeningHistory`，包含曲名、艺人、时间、时长和记录标识，未经加密。统计模块不上传数据。「清空听歌记录…」需要确认，会关闭记录并移除本地统计与导入副本，保留原始文件和歌词库。

## 微信提醒

默认开启「仅任务栏闪烁」。即使 Windows 的通知应用列表里没有微信，只要桌面微信发出任务栏闪烁事件，词岛就能提示「微信请求关注」。这个事件不包含联系人和消息正文。

微信最小化、收进托盘或被其他窗口完全遮住时，词岛可以提醒。微信聊天区域在桌面上可见时会静默，包括分屏使用的情况。可见性通过屏幕上的多个点判断，若窗口只露出极窄一条边，仍可能触发提醒。

点击卡片会立即尝试打开微信，绿色同时用 **220 毫秒**从右向左收回，露出此刻的歌词。提醒自然结束也使用这段退场动画。开启 Windows 减少动画效果时，界面直接切换。

「任务栏闪烁 + 系统通知」是可选模式，需要 Windows 通知访问授权。只有微信实际发送系统通知、且用户勾选「预览联系人和摘要」时，卡片才会使用该通知提供的文字。

## 数据与歌词来源

词岛从本机 Spotify 界面或 Windows 媒体会话获取播放信息。联网匹配歌词时会向 LRCLIB、网易云音乐查询曲名和歌手，也会按歌曲 ID 查找 AMLL 的逐字歌词。匹配效果取决于具体录音版本和词源。

手机播放且电脑版最小化时，若 Windows 媒体时间线连续 6 秒没有更新，词岛会交叉检查桌面播放栏。确认新歌的进度在推进后就会跟随切歌。若两个来源都停在旧歌，词岛仍需等待 Spotify 更新。

Spotify 最小化或隐藏时，实时面板可能停在上一句甚至上一首歌。词岛会优先使用完整同步歌词，按当前播放进度换行。若展开时未匹配到歌词，最小化后 Windows 补全专辑信息，词岛会重新匹配。只有曲名、完整歌手名单和专辑都吻合时，才会额外考虑比播放器长超过 6 秒且不超过 12 秒的非纯音乐版本。此类候选排在常规匹配之后，歌词时间戳保持原样。

### 离线歌词库

切歌时先用手动记住的版本，再查内存和本机离线库。找到匹配的同步歌词后就能离线使用。找不到时，词岛会并行查询在线词库，自动保存选中的同步版，连同已有的逐字时间和译文一起保留。Spotify 实时面板只提供当前句和下一句，所以即使正在显示实时歌词，本地缺词时也会后台查询完整同步版。只有实时片段、纯音乐或空歌词时不会写入离线库。

自动匹配的歌词保存在 `%LOCALAPPDATA%\StillLyrics\LyricsCache`，沿用旧缓存，不再按 30 天或 200 条清理。按曲名、歌手和可用的 Spotify ID 查找，再核对专辑与时长。同名不同专辑或时长明显不同的录音分别保存。选择「这首歌 → 恢复自动匹配」可以跳过本地结果重新搜索。

离线库会随播放曲目增加，文件内含曲名、歌手和歌词。需要清空时，退出词岛后删除 `LyricsCache` 文件夹即可。手动记住的版本和时间偏移单独保存在设置中。

开启「歌词显示 → 按词源时间逐字高亮」后，词岛会尝试用已识别的 Spotify 曲目 ID 查询 AMLL TTML。未能直查时，若网易云版本缺少逐字时间，会按网易云录音 ID 补查。找不到可用的主唱逐字时间时会尝试旧版 YRC。旧库未查过逐字歌词或新识别出 Spotify ID 时，先显示已有歌词，再按需补查。已确认缺少逐字版的结果会保留到手动重新匹配，超时和限流允许后续重试。手动固定的版本始终优先。Spotify 窗口展开时默认优先显示实时歌词，开启「逐字歌词优先」可优先显示逐字版。

要为当前歌曲指定 TTML，可打开「这首歌 → 选择并记住歌词版本…」，选择来源含「AMLL TTML」的候选，或用「导入并记住 LRC、YRC 或 TTML 歌词…」打开不超过 1 MiB 的本地文件。支持逐行时间和逐字时间，具体格式见 [TTML 解析测试](tests/TtmlRegression.cs)。

自动匹配会排除只有时间戳的空歌词，同时保留正常歌词中的间奏空行。优先匹配原名、歌手和时长。Windows 媒体会话提供专辑名时，在同一时长容差范围内优先选同专辑版本。中文歌名带英文译名可作为候选，KTV、Backing Track、TV Size、Acapella 等版本标签会单独区分。旧版自动缓存下次读取时也会重新校验。

界面偏好、记住的歌词版本和时间偏移保存在本机的 `%LOCALAPPDATA%\StillLyrics\settings.json`。反馈问题时，通常只需提供词岛版本、Windows 版本和复现步骤；歌词匹配问题可附曲名、歌手及出错时间点。

替换已有设置时会保留前一份 `settings.json.bak`。启动时如果设置损坏，词岛会优先恢复备份，备份也不可用时加载默认值。损坏的主文件会保留为 `settings.json.damaged-*`。可在歌词诊断窗口查看本次启动的恢复状态。

## 从源码构建

项目使用 C#、Windows Forms 和 .NET Framework。请在 x64 Windows 上打开 PowerShell，进入仓库根目录。构建脚本使用系统的 .NET Framework 编译器和 Windows 元数据。听歌面板的夜景素材已嵌入程序，构建无需下载浏览器 SDK。

```powershell
.\build.ps1 -Check
.\bin\StillLyrics.exe
```

构建微信通知版并验证窗口行为及动效，可运行以下命令。窗口和帧率测试需要交互式桌面，帧率测试需要开启 Windows 动画。

```powershell
.\build.ps1 -WeChatEdition -WindowCheck -FrameCheck
```

如需自行打包 MSIX，请安装含 MakeAppx 的 Windows SDK，并通过 `-MakeAppx` 向构建脚本传入 `makeappx.exe` 的完整路径。

制作本地发布包时，先更新 `packaging/AppxManifest.xml` 中的版本。下面的命令从干净目录构建，执行离线、桌面和在线检查，再解包校验安装版与便携版。通过后 ZIP 写入 `dist`，文件名和程序版本均取自安装清单。

```powershell
.\packaging\Release.ps1 -MakeAppx (Get-Command makeappx.exe).Source -DesktopChecks -OnlineCheck
```

仅运行离线检查时可以省略两个检查开关。桌面测试需要可交互的 Windows 桌面，开启系统动画并保持测试窗口可见。

## 参与开发

程序从 [Program.cs](src/Program.cs) 启动，用户偏好由 [Preferences.cs](src/Preferences.cs) 保存。按要改的功能查找代码：

| 要改的功能 | 源码位置 |
| --- | --- |
| 词岛布局、歌词换行、鼠标交互和动效 | [src/Island](src/Island) |
| Windows 贴靠栏避让 | [窗口检测](src/Island/SnapBar.cs) · [避让和回弹测试](tests/SnapBarRegression.cs) |
| 毛玻璃取样、边缘折射、封面取色和玻璃强度 | [src/Glass](src/Glass) |
| Spotify 播放状态、播放控制和进度同步 | [src/Playback](src/Playback) |
| 本地听歌计时、历史导入、存储及统计窗口 | [src/Listening](src/Listening) · [原生控件](src/Listening/ListeningPanel.cs) · [交互测试](tests/ListeningPanelRegression.cs) |
| 月报、季报、年报与本地动态导出 | [报告窗口](src/Listening/Reports/ReportWindow.cs) · [作品渲染](src/Listening/Reports/ArtworkRenderer.cs) · [计算和导出验证](tests/Reports/README.md) |
| 每小时累计时长 | [按小时归集](src/Listening/Reports/ReportAnalysis.cs) · [报告窗口验证](tests/Reports/NativeCheck.cs) |
| 歌词来源、录音版本匹配和歌词解析 | [src/Lyrics](src/Lyrics) · [社区词库补查](src/Lyrics/CommunityCatalog.cs) · [补查测试](tests/CommunityRegression.cs) |
| 微信通知识别、窗口可见性和提醒卡片 | [src/WeChat](src/WeChat) |

修改功能时，可在 [tests/TimingCheck.cs](tests/TimingCheck.cs) 中补充对应场景，并通过根目录的 [build.ps1](build.ps1) 运行检查。微信通知版的安装脚本和打包清单在 [packaging](packaging)。

项目代码采用 [MIT 许可证](LICENSE)。歌词及专辑封面归各自权利人所有。

</details>
