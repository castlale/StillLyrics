"""Check the 19 native fixture prints, optionally comparing against 1.5.0 fixture PNGs."""
import argparse
from datetime import datetime
import os
from pathlib import Path
import subprocess

import numpy as np
from PIL import Image

from encode import OUTPUT

CHECKS = OUTPUT / 'checks'
PERIODS = ('2026', '2026-Q4', '2026-12')
SHEETS = ('story', 'review', 'insights')


def read_png(path, expected=(1200, 1920)):
    with Image.open(path) as image:
        assert image.format == 'PNG' and image.size == expected, (path, image.format, image.size)
        image.load()
        if 'A' in image.getbands():
            assert image.getchannel('A').getextrema() == (255, 255), (path, 'unexpected transparency')
        rgb = image.convert('RGB')
        assert any(low != high for low, high in rgb.getextrema()), (path, 'blank image')
        return rgb


def compare(image, reference):
    from skimage.metrics import structural_similarity

    difference = np.abs(np.asarray(image, dtype=np.int16) - np.asarray(reference, dtype=np.int16))
    # A 4x reduction compares layout without giving glyph antialiasing disproportionate weight.
    def luma(im):
        return np.asarray(im.convert('L').resize((300, 480), Image.Resampling.BOX))
    return difference.mean(), structural_similarity(luma(image), luma(reference), data_range=255)


def check(folder, reference):
    read_png(folder / 'landscape.png', (2160, 864))
    scores = []

    def inspect(name):
        image = read_png(folder / name)
        if reference:
            error, similarity = compare(image, read_png(reference / name))
            print(f'{name}  MAE={error:.3f}  SSIM={similarity:.4f}')
            scores.append((error, similarity))
        return image

    for key in PERIODS:
        for sheet in SHEETS:
            named = inspect(f'{key}-{sheet}-named.png')
            anonymous = inspect(f'{key}-{sheet}-anonymous.png')
            assert not np.array_equal(named, anonymous), (key, sheet, 'unchanged sharing option')
    inspect('2026-11-story-anonymous.png')
    print('Validated 19 portrait PNGs and one landscape PNG.')
    if scores:
        errors, similarities = zip(*scores)
        print(f'RGB MAE mean={np.mean(errors):.3f} worst={max(errors):.3f}, '
              f'luma SSIM mean={np.mean(similarities):.4f} worst={min(similarities):.4f}')
        # Gross regressions only. Similar scores cannot establish visual approval.
        assert max(errors) < 8 and min(similarities) > .92, 'Large divergence from reference'


def export_local(film):
    history = Path(os.environ['LOCALAPPDATA']) / 'StillLyrics/ListeningHistory'
    prefix = 'film' if film else 'print'
    run = OUTPUT / 'posters' / (prefix + '-' + datetime.now().strftime('%Y%m%d-%H%M%S-%f'))
    run.mkdir(parents=True)
    command = [CHECKS / 'Smoke.exe', 'export', history, run]
    if film:
        command.append('--film')
    subprocess.run(command, check=True, timeout=240, creationflags=subprocess.CREATE_NO_WINDOW)
    for sheet in SHEETS:
        prints = list(run.glob('StillLyrics-' + sheet.title() + '-*.png'))
        assert len(prints) == 3, ('Expected month, quarter and year', sheet)
        for path in prints:
            read_png(path)
    if film:
        assert len(list(run.glob('StillLyrics-Motion-*.mp4'))) == 3, 'Missing film exports'
    print('Local export directory:', run)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--reference', type=Path, help='Directory with 1.5.0 synthetic reference prints')
    parser.add_argument('--local', action='store_true', help='Export named examples using personal history')
    parser.add_argument('--film', action='store_true', help='Export silent motion examples with --local')
    options = parser.parse_args()
    if options.film and not options.local:
        parser.error('--film requires --local')
    if options.local:
        if options.reference:
            parser.error('--reference compares synthetic prints only')
        export_local(options.film)
    else:
        check(CHECKS / 'native', options.reference)
