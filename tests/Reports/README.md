# 听歌报告的离线验证

在项目根目录运行。构建使用缓存的 WebView2 SDK，与正式程序隔离。输出目录为 `dist/ListeningReports-03`。

1. `pwsh -File tests/Reports/build.ps1 -Test` 编译独立报告入口和检查工具，运行合成数据断言。完整程序的 `build.ps1 -WindowCheck` 另有从听歌统计进入报告、复用窗口与读取测试历史的验证。
2. `dist/ListeningReports-03/checks/NativeCheck.exe` 用临时模拟数据运行 WebView2 回归测试，替代系统保存对话框，输出放在 `checks/native`。检查进程退出码和本轮日志时间。实际执行时设置 120 秒超时。
3. `python tests/Reports/preview.py` 通过 Playwright 在本机 Edge 中检查离线页面、空数据、长名称、减少动画、键盘操作、取消导出与布局，使用 Pillow 核对文件尺寸。`python tests/Reports/encode.py` 另外检查视频格式、错误和释放，需 OpenCV。
4. 仅在需要个人样例时，显式指定 `python tests/Reports/preview.py --local --film`。命令只读本机听歌历史，输出有真实名称的图片和无声视频。再用 `python tests/Reports/verify_clips.py` 解码检查分辨率、时长、运动与末帧，需先运行原生测试。个人样例和界面截图不要打包或提交。

独立入口在 `app/ListeningReports.exe`，需要保留同目录运行库。此程序不接管播放、不保存或清空听歌历史。
