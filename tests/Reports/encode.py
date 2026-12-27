"""Check the native encoder's MP4 track and size without inspecting compressed pixels."""
import argparse
from pathlib import Path
import struct

OUTPUT = Path(__file__).resolve().parents[2] / 'dist/NativeVisuals/reports'
FIXTURE = OUTPUT / 'checks/native/2026-11-video-anonymous.mp4'


def boxes(data):
    """Iterate MP4 children by the declared box sizes, including extended-size mdat."""
    offset = 0
    while offset < len(data):
        size, name = struct.unpack_from('>I4s', data, offset)
        header = 8
        if size == 1:
            size, = struct.unpack_from('>Q', data, offset + header)
            header += 8
        elif size == 0:
            size = len(data) - offset
        if size < header or offset + size > len(data):
            raise ValueError(f'Invalid {name!r} at {offset}')
        yield name, data[offset + header:offset + size]
        offset += size


def verify_container(path):
    size = path.stat().st_size
    assert 1024 < size <= 16 * 1024 * 1024, (path, size)
    movie = dict(boxes(memoryview(path.read_bytes())))
    assert movie[b'ftyp'] and movie[b'mdat'], 'Missing MP4 header or samples'
    tracks = [value for name, value in boxes(movie[b'moov']) if name == b'trak']
    assert len(tracks) == 1, 'Expected only a single video track'
    media = dict(boxes(dict(boxes(tracks[0]))[b'mdia']))
    assert media[b'hdlr'][8:12] == b'vide', 'Not a video track'
    table = dict(boxes(dict(boxes(media[b'minf']))[b'stbl']))
    assert table[b'stsd'][12:16] == b'avc1', 'Expected H.264'
    print(path.name, size, 'bytes, single AVC video track, no audio')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('file', nargs='?', type=Path, default=FIXTURE)
    verify_container(parser.parse_args().file)
