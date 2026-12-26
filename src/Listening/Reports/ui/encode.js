'use strict';

// A separate canvas keeps the exported resolution independent of window size and zoom.
const motionFile = (() => {
  const fps = 24;
  const limit = 16 * 1024 * 1024;
  const codecs = [
    ['mp4', 'video/mp4;codecs=avc1.42E01F'],
    ['webm', 'video/webm;codecs=vp9'],
    ['webm', 'video/webm;codecs=vp8']
  ];
  const formats = () => {
    if (!window.MediaRecorder?.isTypeSupported || !HTMLCanvasElement.prototype.captureStream) return [];
    return codecs.filter(([, mime]) => MediaRecorder.isTypeSupported(mime));
  };
  const available = () => formats().length > 0;

  function record([ext, mimeType], draw, seconds, progress, signal) {
    return new Promise((resolve, reject) => {
      let stream, recorder, reader, timer, watchdog, size = 0, done = false;
      const chunks = [];
      const canvas = document.createElement('canvas');
      canvas.width = 750;
      canvas.height = 1200;
      const ctx = canvas.getContext('2d', {alpha:false});
      const abort = () => finish(new DOMException('已取消视频导出。', 'AbortError'));
      const visible = () => {
        if (document.hidden) finish(new Error('窗口已隐藏，请保持报告窗口可见并重新导出。'));
      };
      function finish(error, result) {
        if (done) return;
        done = true;
        clearTimeout(timer);
        clearTimeout(watchdog);
        document.removeEventListener('visibilitychange', visible);
        signal?.removeEventListener('abort', abort);
        if (recorder) {
          recorder.ondataavailable = recorder.onstop = recorder.onerror = null;
          if (recorder.state !== 'inactive') recorder.stop();
        }
        if (reader?.readyState === FileReader.LOADING) reader.abort();
        stream?.getTracks().forEach(track => track.stop());
        canvas.width = canvas.height = 0;
        if (error) reject(error);
        else resolve(result);
      }

      if (signal?.aborted) return abort();
      if (document.hidden) return visible();
      document.addEventListener('visibilitychange', visible);
      signal?.addEventListener('abort', abort);
      watchdog = setTimeout(() => finish(new Error('视频导出超时，请重新尝试。')), seconds * 1000 + 8000);
      const unsupported = () => finish(new DOMException('当前运行时无法编码该视频格式。', 'NotSupportedError'));
      try {
        // The draw loop is the clock. A second frame limiter on captureStream
        // can discard every other frame when the two clocks drift.
        stream = canvas.captureStream();
        recorder = new MediaRecorder(stream, {mimeType, videoBitsPerSecond:4200000});
        recorder.onerror = unsupported;
        recorder.ondataavailable = event => {
          if (!event.data.size) return;
          size += event.data.size;
          if (size > limit) return finish(new Error('视频超过 16 MB，请改用静态图片。'));
          chunks.push(event.data);
        };
        recorder.onstop = () => {
          // An unavailable encoder may deliver only a container header.
          if (size < 1024) return unsupported();
          reader = new FileReader();
          reader.onerror = () => finish(new Error('无法读取导出的视频。'));
          reader.onload = () => finish(null, {ext, base64:reader.result.split(',')[1]});
          reader.readAsDataURL(new Blob(chunks, {type:mimeType}));
        };
        // In Edge a timeslice emits a streaming MP4 without a duration or
        // seek index. Flush once at stop to get a finalized local file.
        recorder.start();
      } catch {
        return unsupported();
      }
      // Use elapsed time, not frame count, so a slow draw skips frames instead of
      // lengthening the film. Hold the closing frame for one capture interval.
      const start = performance.now();
      let next = start;
      function frame() {
        if (done) return;
        const now = performance.now();
        const elapsed = Math.min((now - start) / 1000, seconds);
        try {
          draw(ctx, elapsed);
          progress?.(elapsed / seconds);
        } catch (e) {
          return finish(e);
        }
        if (done) return;
        if (elapsed >= seconds) {
          timer = setTimeout(() => {
            if (recorder.state !== 'inactive') recorder.stop();
          }, 1000 / fps);
        } else {
          next = Math.max(next + 1000 / fps, now);
          timer = setTimeout(frame, Math.max(0, next - performance.now()));
        }
      }
      frame();
    });
  }

  async function encode(draw, seconds, progress, signal) {
    if (!Number.isFinite(seconds) || seconds <= 0 || seconds > 30) throw new RangeError('视频时长须在 30 秒以内。');
    for (const format of formats()) {
      try {
        return await record(format, draw, seconds, progress, signal);
      } catch (e) {
        if (e.name !== 'NotSupportedError') throw e;
      }
    }
    throw new Error('当前运行时不支持视频导出，请改用静态图片。');
  }

  return {available, encode};
})();
