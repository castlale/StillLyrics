"""Decode the native fixture movie. --local opts into the latest explicit personal film export."""
import argparse
from pathlib import Path

import cv2
import numpy as np

from encode import FIXTURE, OUTPUT, verify_container


def compare_motion(path, frames):
    # Original browser exports can skip entire seconds. Match each available
    # reference frame to the nearest native frame at the same playback time.
    old = cv2.VideoCapture(str(path))
    times, errors = [], []
    try:
        assert old.isOpened(), path
        while True:
            ok, frame = old.read()
            if not ok:
                break
            assert frame.shape == (1200, 750, 3), frame.shape
            t = old.get(cv2.CAP_PROP_POS_MSEC) / 1000
            times.append(t)
            index = min(len(frames) - 1, max(0, round(t * 24)))
            sample = cv2.resize(frame, (150, 240), interpolation=cv2.INTER_AREA)
            errors.append(cv2.absdiff(sample, frames[index]).mean())
    finally:
        old.release()
    assert len(times) > 45 and times[0] < .5 and 9.2 < times[-1] < 11.5, 'Invalid reference timeline'
    print(f'{len(times)} reference frames, longest gap {max(np.diff(times)):.3f}s, '
          f'motion MAE mean={np.mean(errors):.3f} worst={max(errors):.3f}')
    assert np.mean(errors) < 10 and max(errors) < 16, 'Large divergence from reference movie'


def verify(path, reference=None):
    verify_container(path)
    cap = cv2.VideoCapture(str(path))
    try:
        assert cap.isOpened(), path
        rate = cap.get(cv2.CAP_PROP_FPS)
        count = 0
        samples, frames = [], []
        while True:
            ok, frame = cap.read()
            if not ok:
                break
            assert frame.shape == (1200, 750, 3), frame.shape
            assert count < 240, 'Excess frames'
            timestamp = cap.get(cv2.CAP_PROP_POS_MSEC)
            if count == 0:
                first = frame
                start = timestamp
            assert abs(timestamp - start - count * 1000 / 24) < 2, ('Irregular timing', count, timestamp)
            if reference:
                frames.append(cv2.resize(frame, (150, 240), interpolation=cv2.INTER_AREA))
            if count % 12 == 0 or count == 239:
                samples.append(cv2.resize(frame, (225, 360), interpolation=cv2.INTER_AREA))
            last = frame
            count += 1
    finally:
        cap.release()
    assert count == 240 and abs(rate - 24) < .01 and abs(count / rate - 10) < .01, (count, rate)
    delta = cv2.absdiff(last, first).mean()
    motion = [cv2.absdiff(a, b).mean() for a, b in zip(samples, samples[1:])]
    assert delta > 2 and min(motion) > .1, ('No visible animation', delta, motion)
    story = path.stem.replace('-video-', '-story-').replace('-Motion-', '-Story-')
    ref = cv2.imread(str(path.with_name(story + '.png')))
    assert ref is not None and ref.shape[:2] == (1920, 1200)
    final = cv2.resize(ref, (750, 1200), interpolation=cv2.INTER_AREA)
    error = cv2.absdiff(last, final).mean()
    print(path.name, count, 'frames', round(rate, 3), 'fps', round(count / rate, 3), 'seconds',
          round(delta, 2), 'mean delta', round(error, 2), 'final frame MAE')
    # Allow lossy H.264 and differences between print and motion rasterization.
    assert error < 10, error
    if reference:
        compare_motion(reference / path.name, frames)
    success, data = cv2.imencode('.jpg', np.hstack(samples[::4]))
    assert success
    data.tofile(path.with_name(path.stem + '-frames.jpg'))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    inputs = parser.add_mutually_exclusive_group()
    inputs.add_argument('--local', action='store_true', help='Verify preview.py --local --film exports')
    inputs.add_argument('--reference', type=Path, help='Directory with 1.5.0 synthetic reference MP4')
    args = parser.parse_args()
    if args.local:
        runs = sorted((OUTPUT / 'posters').glob('film-*'))
        assert runs, 'Run preview.py --local --film before verifying personal exports'
        clips = sorted(runs[-1].glob('StillLyrics-Motion-*.mp4'))
        assert len(clips) == 3, 'Expected a movie for each of month, quarter, year'
        for clip in clips:
            verify(clip)
    else:
        verify(FIXTURE, args.reference)
