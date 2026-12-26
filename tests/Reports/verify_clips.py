"""Check the videos already exported by preview.py --local --film and NativeCheck."""
from pathlib import Path
import cv2
import numpy as np

root = Path(__file__).resolve().parents[2]/'dist/ListeningReports-03'
clips = list((root/'posters').glob('StillLyrics-Motion-*.*'))
assert len(clips) == 3
clips.append(max((root/'checks/native').glob('*video-anonymous.*'),key=lambda f:f.stat().st_mtime))
for path in clips:
    cap = cv2.VideoCapture(str(path))
    assert cap.isOpened()
    rate=cap.get(cv2.CAP_PROP_FPS)
    n=0
    samples=[]
    while True:
        ok,img=cap.read()
        if not ok: break
        assert img.shape[:2] == (1200,750)
        if n==0: first=img
        if cap.get(cv2.CAP_PROP_POS_MSEC) >= len(samples)*1950 and len(samples)<6:
            samples.append(cv2.resize(img,(225,360),interpolation=cv2.INTER_AREA))
        last=img
        n+=1
    cap.release()
    delta=cv2.absdiff(last,first).mean()
    print(path.name,n,round(n/rate,2),'seconds',round(delta,2),'mean delta',len(samples),'samples')
    assert n>45 and 9.2<n/rate<11.5 and len(samples)>=5 and delta>2
    if 'Motion-' in path.name:
        ref=cv2.imread(str(path.with_name(path.stem.replace('Motion','Story')+'.png')))
        final=cv2.resize(ref,(750,1200),interpolation=cv2.INTER_AREA)
        error=cv2.absdiff(last,final).mean()
        print('last frame error',round(error,2))
        assert error<10
    cv2.imwrite(str(root/'checks'/(path.stem+'-frames.jpg')),np.hstack(samples))
