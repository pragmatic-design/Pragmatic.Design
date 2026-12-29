"""The JPEG 2000 references of Pragmatic.Imaging.Codecs.Tests (References/Jpeg2000): J2K codestreams written by
opj_compress, and opj_decompress's decode of each as a PGM or PPM. Runs in the image the Dockerfile beside it builds:

    docker build -t pragmatic-jpeg2000-references scripts/jpeg2000-references
    docker run --rm -v <repository>:/repo pragmatic-jpeg2000-references

Each case is one tile in layer-resolution-component-position order with the default precincts: the codestream features
the decoder's core reads (both wavelets, both colour transforms, every code-block style, quality layers, SOP and EPH
markers, an image offset, subsampled components, a precision other than 8). Tiles, precincts, the other progression
orders and the JP2 container are the cases of a later set.

A reference is never produced by the code it checks: each PGM or PPM is opj_decompress's output. A lossless case is
also checked to be the image that was coded, so a codestream OpenJPEG got wrong never becomes a reference there; a lossy
case is OpenJPEG's decode, which the suite compares with a tolerance of one level."""

import datetime
import json
import pathlib
import subprocess
import tempfile

import numpy as np
from PIL import Image

REPO = pathlib.Path('/repo')
OUT = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Codecs.Tests/References/Jpeg2000'
PHOTOGRAPHS = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Tests/References/Photographs'
TODAY = datetime.date.today().isoformat()
COFFEE = 'skimage.data.coffee (Pragmatic.Imaging.Tests/References/Photographs/coffee.png), the crop [120:271, 200:403]'
COFFEE_LICENCE = 'CC0 by the photographer (Rachel Michetti), as Photographs/references.json records'

# name: (source, opj_compress options, lossless, what it exercises)
CASES = {
    'grey-reversible': ('grey', ['-n', '5'], True, 'the 5/3 wavelet, five resolutions'),
    'grey-no-wavelet': ('grey', ['-n', '1'], True, 'one resolution, no wavelet'),
    'grey-code-block-16': ('grey', ['-b', '16,16'], True, '16 x 16 code-blocks'),
    'grey-code-block-modes': ('grey', ['-b', '32,32', '-M', '63'], True,
                              'every code-block style: bypass, reset, restart, vertically causal, predictable termination, segmentation symbols'),
    'grey-bypass': ('grey', ['-M', '1'], True, 'the arithmetic coding bypass'),
    'grey-bypass-layers': ('grey', ['-M', '1', '-r', '30,10'], False, 'the bypass in two lossy quality layers'),
    'grey-layers': ('grey', ['-r', '40,10,1'], True, 'three quality layers, the last lossless'),
    'grey-sop-eph': ('grey', ['-SOP', '-EPH'], True, 'SOP and EPH markers around each packet header'),
    'grey-offset': ('grey', ['-d', '13,7'], True, 'an image offset of (13, 7) on the reference grid'),
    'grey-subsampled': ('grey', ['-s', '2,3'], True, 'a component subsampled by 2 across and 3 down'),
    'grey-irreversible': ('grey', ['-I', '-q', '36'], False, 'the 9/7 wavelet and scalar quantization'),
    'grey12-reversible': ('grey12', [], True, '12-bit samples, the 5/3 wavelet'),
    'grey12-irreversible': ('grey12', ['-I', '-r', '8'], False, '12-bit samples, the 9/7 wavelet'),
    'rgb-reversible': ('rgb', [], True, 'three components and the reversible colour transform'),
    'rgb-no-transform': ('rgb', ['-mct', '0'], True, 'three components with no colour transform'),
    'rgb-irreversible': ('rgb', ['-I', '-r', '12'], False, 'the 9/7 wavelet and the irreversible colour transform'),
}


def sources():
    with Image.open(PHOTOGRAPHS / 'coffee.png') as photo:
        rgb = np.asarray(photo.convert('RGB'))[120:271, 200:403]
    grey = np.asarray(Image.fromarray(rgb).convert('L'))
    y, x = np.mgrid[0:61, 0:97]
    rng = np.random.default_rng(993)
    grey12 = ((x * 4095 // 96 + y * 37 + rng.integers(0, 200, size=x.shape)) % 4096).astype(np.uint16)
    return {'grey': (grey, 255), 'rgb': (rgb, 255), 'grey12': (grey12, 4095)}


def write_pnm(path, pixels, maxval):
    magic = b'P6' if pixels.ndim == 3 else b'P5'
    height, width = pixels.shape[:2]
    data = pixels.astype('>u2' if maxval > 255 else np.uint8).tobytes()
    path.write_bytes(magic + f'\n{width} {height}\n{maxval}\n'.encode() + data)


def read_pnm(path):
    data = path.read_bytes()
    fields, position = [], 0
    while len(fields) < 4:
        while data[position:position + 1].isspace():
            position += 1
        if data[position:position + 1] == b'#':
            position = data.index(b'\n', position)
            continue
        end = position
        while not data[end:end + 1].isspace():
            end += 1
        fields.append(data[position:end])
        position = end
    magic, width, height, maxval = fields[0], int(fields[1]), int(fields[2]), int(fields[3])
    channels = 3 if magic == b'P6' else 1
    dtype = '>u2' if maxval > 255 else np.uint8
    pixels = np.frombuffer(data[position + 1:], dtype=dtype, count=width * height * channels)
    return pixels.reshape((height, width, channels) if channels == 3 else (height, width)), maxval


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for old in list(OUT.glob('*.j2k')) + list(OUT.glob('*.pgm')) + list(OUT.glob('*.ppm')):
        old.unlink()
    tool = subprocess.run(['apk', 'info', '-v', 'openjpeg-tools'], capture_output=True, text=True).stdout.split()[0]
    images = sources()
    entries = {}
    with tempfile.TemporaryDirectory() as work:
        work = pathlib.Path(work)
        for name, (source, options, lossless, what) in CASES.items():
            pixels, maxval = images[source]
            suffix = '.ppm' if pixels.ndim == 3 else '.pgm'
            original = work / (name + suffix)
            write_pnm(original, pixels, maxval)
            stream = OUT / (name + '.j2k')
            subprocess.run(['opj_compress', '-i', str(original), '-o', str(stream), *options], check=True, capture_output=True)
            decoded = OUT / (name + suffix)
            subprocess.run(['opj_decompress', '-i', str(stream), '-o', str(decoded)], check=True, capture_output=True)
            back, back_max = read_pnm(decoded)
            if lossless and (back_max != maxval or not np.array_equal(back, pixels)):
                raise SystemExit(f'{name}: OpenJPEG does not decode the lossless codestream to the image coded')
            is_coffee = source != 'grey12'
            origin = COFFEE + ('' if source == 'rgb' else ', as luma') if is_coffee else 'synthetic, drawn by the script'
            licence = COFFEE_LICENCE if is_coffee else 'none needed: drawn by the script'
            entries[stream.name] = {
                'origin': origin,
                'licence': licence,
                'producedBy': f'{tool}: opj_compress {" ".join(options)}'.rstrip() + f', {what}',
                'date': TODAY,
            }
            entries[decoded.name] = {
                'origin': stream.name,
                'licence': licence,
                'producedBy': f'{tool}: opj_decompress' + (', checked by the script to be the image coded' if lossless else ''),
                'lossless': lossless,
                'date': TODAY,
            }
    manifest = {
        'about': 'Every reference in this directory, with what produced it. Regenerate with scripts/jpeg2000-references '
                 '(its Dockerfile); a reference is never produced by the code it checks.',
        'references': dict(sorted(entries.items())),
    }
    (OUT / 'references.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8', newline='\n')


main()
