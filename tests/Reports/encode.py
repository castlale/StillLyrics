"""Exercise the offline canvas recorder with synthetic frames in Windows Edge."""
import base64
from pathlib import Path

from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / 'dist/ListeningReports-03/encoder'
OUT.mkdir(exist_ok=True, parents=True)
SCRIPT = ROOT / 'src/Listening/Reports/ui/encode.js'

SETUP = """
() => {
  const capture = HTMLCanvasElement.prototype.captureStream;
  window.tracks = [];
  HTMLCanvasElement.prototype.captureStream = function (...args) {
    const stream = capture.apply(this, args);
    tracks.push(...stream.getTracks());
    return stream;
  };
  window.paint = (ctx, time) => {
    ctx.fillStyle = time < 0.65 ? '#ce3503' : '#188361';
    ctx.fillRect(0,0,750,1200);
    ctx.fillStyle = '#f7e5ac';
    ctx.fillRect(30 + time*350,120,40,480);
  };
  return motionFile.available();
}
"""
RECORD = """
async fallback => {
  const supported = MediaRecorder.isTypeSupported;
  if (fallback) MediaRecorder.isTypeSupported = mime => mime.includes('webm') && supported.call(MediaRecorder,mime);
  try {
    const samples = [];
    const movie = await motionFile.encode(paint,fallback ? 1.4 : 10, value => samples.push(value));
    if (samples.at(-1) !== 1 || samples.length < 8) throw Error('progress');
    return movie;
  } finally { MediaRecorder.isTypeSupported = supported; }
}
"""
INTERRUPT = """
async () => {
  const results = [];
  const controller = new AbortController();
  const check = async (draw,signal) => {
    try { await motionFile.encode(draw,2,null,signal); results.push('unexpected success'); }
    catch(e) {results.push(e.name);}
  };
  setTimeout(() => controller.abort(),100);
  await check(paint,controller.signal);
  await check(paint,controller.signal);
  await check(() => {throw new TypeError('draw');});
  setTimeout(() => {
    Object.defineProperty(document,'hidden',{configurable:true,value:true});
    document.dispatchEvent(new Event('visibilitychange'));
  }, 80);
  await check(paint);
  await check(paint);
  delete document.hidden;
  return results;
}
"""

METADATA = """
async ({ext,base64}) => {
  const v = document.createElement('video');
  const bytes = Uint8Array.from(atob(base64),c=>c.charCodeAt(0));
  const url = URL.createObjectURL(new Blob([bytes],{type:'video/'+ext}));
  try {
    return await new Promise((resolve,reject) => {
      v.onloadedmetadata = () => {v.currentTime = v.duration * .8;};
      v.onseeked = () => resolve([v.videoWidth,v.videoHeight,v.duration,v.currentTime]);
      v.onerror = () => reject(Error('video loading failed'));
      v.src = url;
    });
  } finally {URL.revokeObjectURL(url);}
}
"""

def verify(movie, tag):
    ext = movie['ext']
    data = base64.b64decode(movie['base64'], validate=True)
    assert ext in ('mp4', 'webm') and 0 < len(data) <= 16 * 1024 * 1024
    if ext == 'mp4':
        assert data[4:8] == b'ftyp' and b'moov' in data and b'mdat' in data
        assert b'avc1' in data and b'soun' not in data
    else:
        assert data[:4] == bytes.fromhex('1a45dfa3')
    print(tag, ext, len(data), data[:48].hex(), flush=True)
    path = OUT / (tag + '.' + ext)
    path.write_bytes(data)
    w,h,seconds,seek = page.evaluate(METADATA,movie)
    print('playback',w,h,seconds,seek,flush=True)
    assert (w,h) == (750,1200) and abs(seconds-(10 if tag == 'default' else 1.4)) < .5
    assert abs(seek - seconds*.8) < .2
    import cv2
    cap = cv2.VideoCapture(str(path))
    try:
        assert cap.isOpened()
        fps = cap.get(cv2.CAP_PROP_FPS)
        samples = []
        while True:
            ok, frame = cap.read()
            if not ok:
                break
            assert frame.shape == (1200,750,3)
            samples.append(tuple(map(int,frame[900,500])))
        print('decoded',len(samples),fps,samples[0],samples[-1],flush=True)
        assert len(samples) >= 8 and samples[0][2] > 160 and samples[-1][1] > 100
        if ext == 'mp4':
            assert abs(len(samples)/fps - 10) < 0.5
    finally:
        cap.release()

with sync_playwright() as playwright:
    browser = playwright.chromium.launch(channel='msedge', headless=True, args=['--disable-background-networking'])
    try:
        print(browser.version, flush=True)
        page = browser.new_page(offline=True)
        errors = []
        page.on('pageerror', lambda err: errors.append(str(err)))
        page.route('**/*', lambda route: route.fulfill(body='<title>Offline</title>',content_type='text/html'))
        page.goto('https://reports.test/')
        page.add_script_tag(path=str(SCRIPT))
        assert page.evaluate(SETUP)
        verify(page.evaluate(RECORD,False),'default')
        webm = page.evaluate(RECORD,True)
        assert webm['ext'] == 'webm'
        verify(webm,'fallback')
        assert page.evaluate(INTERRUPT) == ['AbortError','AbortError','TypeError','Error','Error']
        assert page.evaluate("tracks.every(t=>t.kind==='video' && t.readyState==='ended')")
        assert not errors, errors
        print('Encoder checks passed')
    finally:
        browser.close()
