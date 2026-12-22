"""The AV1 references of Pragmatic.Imaging.Codecs.Tests (References/Av1): still pictures written by aomenc, each with
the syntax libaom decodes from it and the frame before and after each loop filter, and the same for the AV1 payload of
the native encoder's AVIF files already in the directory (native-*.avif) and of AVIF files from libavif's test suite,
which it downloads (libavif-*.avif). It also writes the decoder's default CDF tables (Av1/Decoding/Av1DefaultCdfTables.*)
with gen-cdfs.c, and its inverse quantizer matrices (Av1/Decoding/Av1QuantizerMatrices.bin.gz) with gen-qm.c. Runs in
the image the Dockerfile beside it builds:

    docker build -t pragmatic-av1-references scripts/av1-references
    docker run --rm -v <repository>:/repo pragmatic-av1-references

A reference is never produced by the code it checks: the syntax is libaom's, printed by syntax_dump.h."""

import datetime
import gzip
import json
import os
import pathlib
import struct
import subprocess
import tempfile
import urllib.request

from PIL import Image, ImageDraw

REPO = pathlib.Path('/repo')
PHOTOGRAPHS = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Tests/References/Photographs'
OUT = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Codecs.Tests/References/Av1'
CDFS = REPO / 'Pragmatic.Imaging/src/Pragmatic.Imaging.Codecs/Av1/Decoding'
LIBAOM = 'libaom v3.13.1 (d772e334cc724105040382a977ebb10dfd393293), built with AOM_TARGET_CPU=generic'
TODAY = datetime.date.today().isoformat()

# Each still picture: the photograph, the crop (width, height, left, top), the ffmpeg pixel format, aomenc's options.
# A --cpu-used among the options replaces the default 6: aomenc's faster speeds leave filter intra, delta q and lf and
# loop restoration out of an all-intra frame, and these pictures exist to carry them.
STILLS = [
    ('coffee-420', 'coffee', (203, 137, 220, 120), 'yuv420p',
     ['--cq-level=32']),
    ('chelsea-420-full-header', 'chelsea', (248, 160, 100, 60), 'yuv420p',
     ['--full-still-picture-hdr', '--cpu-used=0', '--cq-level=40', '--enable-restoration=1', '--enable-cdef=1',
      '--deltaq-mode=4', '--delta-lf-mode=1', '--enable-filter-intra=1']),
    ('astronaut-444', 'astronaut', (160, 128, 180, 60), 'yuv444p',
     ['--profile=1', '--cq-level=28']),
    ('astronaut-422-10bit', 'astronaut', (176, 120, 160, 200), 'yuv422p10le',
     ['--profile=2', '--bit-depth=10', '--input-bit-depth=10', '--cq-level=30']),
    ('coffee-420-12bit', 'coffee', (150, 100, 300, 200), 'yuv420p12le',
     ['--profile=2', '--bit-depth=12', '--input-bit-depth=12', '--cq-level=36']),
    ('chelsea-monochrome', 'chelsea', (128, 96, 200, 100), 'yuv420p',
     ['--monochrome', '--cq-level=30']),
    ('coffee-lossless', 'coffee', (96, 64, 260, 160), 'yuv420p',
     ['--lossless=1']),
    ('rocket-tiles-128', 'rocket', (400, 300, 10, 200), 'yuv420p',
     ['--sb-size=128', '--tile-columns=1', '--tile-rows=1', '--cq-level=44']),
    ('rocket-tiles-uneven', 'rocket', (330, 200, 50, 300), 'yuv420p',
     ['--sb-size=64', '--tile-width=2,3', '--tile-height=2', '--cq-level=44']),
    ('coffee-superres', 'coffee', (240, 160, 180, 100), 'yuv420p',
     ['--full-still-picture-hdr', '--cpu-used=2', '--superres-mode=1', '--superres-denominator=12',
      '--superres-kf-denominator=12', '--enable-restoration=1', '--cq-level=36']),
    ('chelsea-qm', 'chelsea', (200, 136, 150, 80), 'yuv420p',
     ['--enable-qm=1', '--qm-min=4', '--qm-max=10', '--cq-level=34']),
    ('astronaut-grain', 'astronaut', (128, 96, 200, 250), 'yuv420p',
     ['--full-still-picture-hdr', '--film-grain-test=1', '--cq-level=36']),
    ('coffee-reduced-tx-no-cdf-update', 'coffee', (136, 104, 120, 220), 'yuv420p',
     ['--reduced-tx-type-set=1', '--cdf-update-mode=0', '--cq-level=24']),
    ('rocket-sky-tx64', 'rocket', (256, 192, 0, 0), 'yuv420p',
     ['--cpu-used=2', '--enable-tx64=1', '--cq-level=20']),
    ('screen-palette-intrabc', None, (256, 160, 0, 0), 'yuv444p',
     ['--profile=1', '--tune-content=screen', '--enable-palette=1', '--enable-intrabc=1', '--cq-level=20']),
    ('screen-420-intrabc', None, (256, 160, 0, 0), 'yuv420p',
     ['--tune-content=screen', '--enable-palette=1', '--enable-intrabc=1', '--cq-level=20']),
    # 100 wide: the last luma column of 8x8 blocks is half outside, and at speed 0 the encoder splits its transforms, so
    # chroma from luma pads the luma it stored to the chroma transform's width.
    ('coffee-cfl-right-edge', 'coffee', (100, 68, 240, 150), 'yuv420p', ['--cpu-used=0', '--cq-level=24']),
    # The loop filters on the subsamplings and superblock sizes the pictures above leave out, and at the edges of an
    # odd size: deblocking at every sharpness, CDEF, and both loop restoration filters.
    ('chelsea-444-filters', 'chelsea', (150, 110, 120, 70), 'yuv444p',
     ['--profile=1', '--cpu-used=2', '--cq-level=44', '--enable-restoration=1', '--enable-cdef=1']),
    ('coffee-422-filters', 'coffee', (182, 118, 200, 110), 'yuv422p',
     ['--profile=2', '--cpu-used=2', '--cq-level=44', '--enable-restoration=1', '--enable-cdef=1']),
    ('rocket-128-filters', 'rocket', (300, 226, 30, 150), 'yuv420p',
     ['--sb-size=128', '--cpu-used=2', '--cq-level=48', '--enable-restoration=1', '--enable-cdef=1',
      '--sharpness=5']),
    ('astronaut-sharpness-7', 'astronaut', (121, 93, 190, 70), 'yuv420p',
     ['--cpu-used=4', '--cq-level=52', '--sharpness=7', '--enable-restoration=1']),
    ('chelsea-superres-cdef', 'chelsea', (210, 140, 90, 50), 'yuv420p',
     ['--full-still-picture-hdr', '--cpu-used=2', '--superres-mode=1', '--superres-denominator=9',
      '--superres-kf-denominator=9', '--enable-restoration=1', '--enable-cdef=1', '--cq-level=40']),
]

# The grid step, across and down, of each drawn picture. An odd step lets intra block copy point an odd number of
# luma pixels away, which lands halfway between two samples of a subsampled chroma plane.
SCREEN_STEPS = {
    'screen-palette-intrabc': (27, 20),
    'screen-420-intrabc': (27, 21),
}

# AVIF files of libavif's test suite, at a tag, with the licence its tests/data/README.md states for each. Each is kept
# here as libavif-<name>.avif; its primary item is decoded like the native encoder's files.
LIBAVIF_TAG = 'v1.4.2'
LIBAVIF_RAW = f'https://raw.githubusercontent.com/AOMediaCodec/libavif/{LIBAVIF_TAG}/tests/data/'
LIBAVIF_LICENCE = 'BSD-2-Clause, Copyright 2019 Joe Drago (libavif LICENSE, which tests/data/README.md names for it)'
KODAK_LICENCE = 'Released by the Eastman Kodak Company for unrestricted usage (libavif tests/data/README.md)'
LIBAVIF_FILES = {
    'io/kodim03_yuv420_8bpc.avif': KODAK_LICENCE,
    'io/kodim23_yuv420_8bpc.avif': KODAK_LICENCE,
    'paris_icc_exif_xmp.avif': LIBAVIF_LICENCE,
    'circle_custom_properties.avif': LIBAVIF_LICENCE,
    'abc_color_irot_alpha_NOirot.avif': LIBAVIF_LICENCE,
    'extended_pixi.avif': LIBAVIF_LICENCE,
    'white_1x1.avif': LIBAVIF_LICENCE,
}


# What decodes those files to RGB: libavif's own avifdec, over dav1d rather than libaom so the AV1 decoder is not the one
# the frame references come from, and without libyuv, so the YUV to RGB conversion is libavif's built-in one.
AVIFDEC = (f'avifdec of libavif {LIBAVIF_TAG} (c5240fc79fe5c2407e10afd35f5505ef6333ea49) over dav1d 1.0.0 (Debian '
           '1.0.0-2+deb12u1), built without libyuv')


def libavif_name(source):
    return 'libavif-' + source.split('/')[-1]


def libavif_reference(name):
    source = next(s for s in LIBAVIF_FILES if libavif_name(s) == name)
    return {
        'origin': f'libavif {LIBAVIF_TAG}, tests/data/{source}',
        'licence': LIBAVIF_FILES[source],
        'producedBy': f'downloaded unchanged from {LIBAVIF_RAW}{source}',
        'date': TODAY,
    }


PHOTOGRAPH_ORIGINS = {
    name: entry for name, entry in json.loads((PHOTOGRAPHS / 'references.json').read_text())['references'].items()
}


def screen_content(path, width, height, column_step, row_step):
    """Text-like strokes and flat fills in a few colours, repeated: what palette and intra block copy are for."""
    image = Image.new('RGB', (width, height), (250, 250, 245))
    draw = ImageDraw.Draw(image)
    draw.rectangle((0, 0, width - 1, 23), fill=(30, 60, 140))
    for row in range(6):
        y = 34 + row * row_step
        for column in range(9):
            x = 8 + column * column_step
            draw.rectangle((x, y, x + 20, y + 11), outline=(20, 20, 20))
            draw.line((x + 3, y + 3, x + 17, y + 8), fill=(200, 40, 40), width=2)
    draw.ellipse((180, 100, 240, 150), fill=(40, 160, 70))
    image.save(path)


def y4m(source, crop, pixel_format, path):
    width, height, left, top = crop
    subprocess.run(['ffmpeg', '-loglevel', 'error', '-y', '-i', str(source), '-vf',
                    f'crop={width}:{height}:{left}:{top}', '-pix_fmt', pixel_format, '-strict', '-1',
                    '-f', 'yuv4mpegpipe', str(path)], check=True)


# The frame after each loop filter, in the order libaom runs them: the stage's file suffix, syntax_dump_stage's variable,
# and what the file holds.
STAGES = [
    ('deblocked', 'SYNTAX_DUMP_DEBLOCKED', 'the frame after the deblocking filter'),
    ('cdef', 'SYNTAX_DUMP_CDEF', 'the frame after CDEF'),
    ('upscaled', 'SYNTAX_DUMP_UPSCALED', 'the frame after superres'),
    ('filtered', 'SYNTAX_DUMP_FILTERED', 'the frame after loop restoration, the decoded picture before film grain'),
]


def syntax(obu, path, recon_path):
    """libaom's syntax for one temporal unit in Section 5 form, the frame its tiles reconstruct before any loop filter
    (syntax_dump_recon), and the frame after each loop filter (syntax_dump_stage), all gzipped. A stage is written only
    where it changes the frame before it: a missing one equals the stage before. Returns the block count and the stages
    written."""
    with tempfile.TemporaryDirectory() as scratch:
        scratch = pathlib.Path(scratch)
        recon = scratch / 'recon'
        env = {**os.environ, 'SYNTAX_DUMP_RECON': str(recon)}
        for suffix, variable, _ in STAGES:
            env[variable] = str(scratch / suffix)
        result = subprocess.run(['aomdec', '--threads=1', '--row-mt=0', '--rawvideo', '-o', '/dev/null', str(obu)],
                                check=True, capture_output=True, text=True, env=env)
        previous = recon.read_bytes()
        recon_path.write_bytes(gzip.compress(previous, mtime=0))
        written = []
        for suffix, _, description in STAGES:
            stage_path = recon_path.with_name(recon_path.name.replace('.recon.gz', f'.{suffix}.gz'))
            stage = scratch / suffix
            current = stage.read_bytes() if stage.exists() else previous
            if current == previous:
                stage_path.unlink(missing_ok=True)
                continue
            stage_path.write_bytes(gzip.compress(current, mtime=0))
            written.append((stage_path.name, description))
            previous = current
    path.write_bytes(gzip.compress(result.stderr.encode(), mtime=0))
    return result.stderr.count('\nB ') + result.stderr.startswith('B '), written


def stage_references(references, origin, written, producer):
    for name, description in written:
        references[name] = {
            'origin': origin,
            'producedBy': f'{producer}: {description}, each plane row by row',
            'date': TODAY,
        }


def boxes(data, start, end):
    while start < end:
        size, kind = struct.unpack_from('>I4s', data, start)
        header = 8
        if size == 1:
            size = struct.unpack_from('>Q', data, start + 8)[0]
            header = 16
        yield kind.decode(), start + header, start + size
        start += size


def av1_payload(avif):
    """The primary item's bytes: the AV1 OBUs of a single-item AVIF file."""
    data = avif.read_bytes()
    meta = next((b, e) for kind, b, e in boxes(data, 0, len(data)) if kind == 'meta')
    children = {kind: (b, e) for kind, b, e in boxes(data, meta[0] + 4, meta[1])}
    pitm = children['pitm'][0]
    primary = struct.unpack_from('>H', data, pitm + 4)[0]
    at = children['iloc'][0]
    version = data[at]
    at += 4
    offset_size, length_size = data[at] >> 4, data[at] & 15
    base_size, index_size = data[at + 1] >> 4, (data[at + 1] & 15) if version else 0
    at += 2
    count = struct.unpack_from('>H' if version < 2 else '>I', data, at)[0]
    at += 2 if version < 2 else 4

    def read(size):
        nonlocal at
        value = int.from_bytes(data[at:at + size], 'big') if size else 0
        at += size
        return value

    for _ in range(count):
        item = read(2 if version < 2 else 4)
        if version:
            read(2)
        read(2)
        base = read(base_size)
        extents = read(2)
        payload = b''
        for _ in range(extents):
            read(index_size)
            offset = read(offset_size)
            length = read(length_size)
            payload += data[base + offset:base + offset + length]
        if item == primary:
            return payload
    raise SystemExit(f'{avif}: no primary item')


def main():
    for old in CDFS.glob('Av1DefaultCdfTables.Part*.cs'):
        old.unlink()
    subprocess.run(['gen-cdfs', str(CDFS)], check=True)
    with tempfile.TemporaryDirectory() as scratch:
        matrices = pathlib.Path(scratch) / 'qm.bin'
        subprocess.run(['gen-qm', str(matrices)], check=True)
        (CDFS / 'Av1QuantizerMatrices.bin.gz').write_bytes(gzip.compress(matrices.read_bytes(), mtime=0))
    OUT.mkdir(parents=True, exist_ok=True)
    manifest_path = OUT / 'references.json'
    previous = json.loads(manifest_path.read_text())['references'] if manifest_path.exists() else {}
    references = {}
    scans = subprocess.run(['gen-scans'], check=True, capture_output=True, text=True).stdout
    (OUT / 'libaom-scans.txt.gz').write_bytes(gzip.compress(scans.encode(), mtime=0))
    references['libaom-scans.txt.gz'] = {
        'origin': f'{LIBAOM}: av1_scan_orders',
        'producedBy': 'scripts/av1-references/gen-scans.c: "size type: positions" for each of the 19 transform sizes '
                      'and 16 types, positions column-major as libaom holds coefficients',
        'date': TODAY,
    }
    transforms = subprocess.run(['gen-itx'], check=True, capture_output=True, text=True).stdout
    (OUT / 'libaom-inverse-transforms.txt.gz').write_bytes(gzip.compress(transforms.encode(), mtime=0))
    references['libaom-inverse-transforms.txt.gz'] = {
        'origin': f'{LIBAOM}: av1_highbd_inv_txfm_add_c and av1_highbd_iwht4x4_add',
        'producedBy': 'scripts/av1-references/gen-itx.c: "size type bd: coefficients; prediction; result" for every '
                      'transform size and type at 8, 10 and 12 bits, from pseudo-random coefficients with a fixed seed',
        'date': TODAY,
    }
    with tempfile.TemporaryDirectory() as scratch:
        scratch = pathlib.Path(scratch)
        for name, photograph, crop, pixel_format, options in STILLS:
            source = scratch / f'{name}.png'
            if photograph is None:
                screen_content(source, crop[0], crop[1], *SCREEN_STEPS[name])
                origin = 'drawn by scripts/av1-references/make-references.py with Pillow: rectangles, strokes, an ellipse'
                licence = 'Part of this repository'
            else:
                source = PHOTOGRAPHS / f'{photograph}.png'
                origin = PHOTOGRAPH_ORIGINS[f'{photograph}.png']['origin']
                licence = PHOTOGRAPH_ORIGINS[f'{photograph}.png']['licence']
            raw = scratch / f'{name}.y4m'
            y4m(source, crop, pixel_format, raw)
            obu = OUT / f'{name}.obu'
            command = ['aomenc', '--allintra', '--limit=1', '--obu', '--threads=1', '--cpu-used=6', '--end-usage=q',
                       *options, '-o', str(obu), str(raw)]
            subprocess.run(command, check=True, capture_output=True)
            blocks, written = syntax(obu, OUT / f'{name}.obu.syntax.gz', OUT / f'{name}.obu.recon.gz')
            stage_references(references, f'{name}.obu', written,
                             f'aomdec of {LIBAOM}, with scripts/av1-references/syntax_dump.h')
            width, height, left, top = crop
            references[f'{name}.obu'] = {
                'origin': origin,
                'licence': licence,
                'producedBy': f'scripts/av1-references/make-references.py, ffmpeg crop {width}x{height}+{left}+{top} '
                              f'as {pixel_format}, then {LIBAOM}: aomenc {" ".join(command[1:-3])}',
                'date': TODAY,
            }
            references[f'{name}.obu.syntax.gz'] = {
                'origin': f'{name}.obu',
                'producedBy': f'aomdec of {LIBAOM}, with scripts/av1-references/syntax_dump.h: {blocks} blocks',
                'date': TODAY,
            }
            references[f'{name}.obu.recon.gz'] = {
                'origin': f'{name}.obu',
                'producedBy': f'aomdec of {LIBAOM}, with scripts/av1-references/syntax_dump.h: the frame before any '
                              'loop filter, each plane row by row',
                'date': TODAY,
            }
        for source, _ in LIBAVIF_FILES.items():
            target = OUT / libavif_name(source)
            if not target.exists():
                with urllib.request.urlopen(LIBAVIF_RAW + source) as response:
                    target.write_bytes(response.read())
        for avif in sorted([*OUT.glob('native-*.avif'), *OUT.glob('libavif-*.avif')]):
            obu = scratch / f'{avif.stem}.obu'
            payload = av1_payload(avif)
            # The AVIF specification asks writers to leave the temporal delimiter out of an item; ravif keeps it.
            obu.write_bytes(payload if payload.startswith(b'\x12\x00') else b'\x12\x00' + payload)
            blocks, written = syntax(obu, OUT / f'{avif.name}.syntax.gz', OUT / f'{avif.name}.recon.gz')
            stage_references(references, avif.name, written,
                             f'aomdec of {LIBAOM}, with scripts/av1-references/syntax_dump.h, on the primary item')
            references[avif.name] = previous[avif.name] if avif.name in previous else libavif_reference(avif.name)
            references[f'{avif.name}.syntax.gz'] = {
                'origin': avif.name,
                'producedBy': f'aomdec of {LIBAOM}, with scripts/av1-references/syntax_dump.h, on the primary item, '
                              f'which starts with a temporal delimiter: {blocks} blocks',
                'date': TODAY,
            }
            references[f'{avif.name}.recon.gz'] = {
                'origin': avif.name,
                'producedBy': f'aomdec of {LIBAOM}, with scripts/av1-references/syntax_dump.h, on the primary item: '
                              'the frame before any loop filter, each plane row by row',
                'date': TODAY,
            }
            decoded = OUT / f'{avif.name}.libavif.png'
            subprocess.run(['avifdec', '--depth', '8', '--png-compress', '9', str(avif), str(decoded)],
                           check=True, capture_output=True)
            references[decoded.name] = {
                'origin': avif.name,
                'producedBy': f'{AVIFDEC} --depth 8 --png-compress 9: the file decoded to RGB, as libavif shows it',
                'date': TODAY,
            }
    manifest = {
        'about': 'Every reference in this directory, with what produced it. Regenerate with '
                 'scripts/av1-references/make-references.py; a reference is never produced by the code it checks.',
        'references': dict(sorted(references.items())),
    }
    manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + '\n')


main()
