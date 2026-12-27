# 听歌报告的原生渲染回归

原生回归还从当前报告实际点开「一天的轮廓」，覆盖年、季、月和切至上月后的 24 个时段。窗口内核对每个小时和总量、滚动时的固定尺度、关闭返回时的作品和选项，空记录下检查入口不可用。四个时段窗口截图以 `-dial-window.png` 结尾。

在 Windows x64 项目根目录运行。独立构建输出在 `dist/NativeVisuals/reports`。默认检查只使用合成记录，窗口、图像和短片均由原生程序生成。

1. 运行 `pwsh -File tests/Reports/build.ps1 -Test` 编译报告程序和检查工具，并验证报告计算。主程序的 `build.ps1 -WindowCheck` 另测听歌统计、键盘操作与报告窗口复用。
2. 在可交互桌面运行 `dist/NativeVisuals/reports/checks/NativeCheck.exe`。检查进程退出码和本轮 `checks/native/native.log`。程序在 `checks/native` 生成原生窗口截图、19 张 1200 × 1920 竖图、1 张 2160 × 864 横图和 1 部无声 MP4。传入 `--empty` 单独检查空记录。
3. 运行下面两个命令核验合成文件。Python 需安装 Pillow、NumPy 和 OpenCV。短片检查会调用 `encode.py` 验证 MP4 只有一条 H.264 视频轨，再逐帧解码 750 × 1200 画面，核对 24 帧/秒、240 帧、10 秒时长、逐帧时间戳、每半秒的运动和末帧。抽帧图写入短片所在目录。

```powershell
python -B tests/Reports/preview.py
python -B tests/Reports/verify_clips.py
```

如保留了 1.5.0 同一批合成竖图或短片，可按需执行下列对照。图像对照另需 scikit-image。横图和窗口截图不计入 19 张竖图的相似度。

```powershell
python -B tests/Reports/preview.py --reference dist/ListeningReports-03/checks/native
python -B tests/Reports/verify_clips.py --reference dist/ListeningReports-03/checks/native
```

每张竖图的原尺寸 RGB 平均绝对误差须小于 8（通道范围 0–255），缩小到 300 × 480 后的亮度结构相似度须大于 0.92。短片对照按旧片实际时间戳匹配新版帧，缩至 150 × 240 后计算帧间平均绝对误差，要求均值小于 10，最差帧小于 16。脚本报告旧片最长帧间隔，缺帧时段无法对照。指标用来发现明显偏差，字体、换行和动效仍需看实际界面。

## 个人样例

仅在明确需要时运行 `python -B tests/Reports/preview.py --local`。命令通过 `checks/Smoke.exe` 读取本机已有历史，将含真实曲名和艺人名称的图片写入独立的 `posters/print-时间戳` 目录。加 `--film` 会将图像和短片一起写入 `posters/film-时间戳`，可用 `python -B tests/Reports/verify_clips.py --local` 检查最近一批个人短片。

独立查看器 `app/ListeningReports.exe` 也读取本机听歌历史。不要打包或提交个人样例、窗口截图和历史数据。
