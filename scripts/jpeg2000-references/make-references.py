"""The JPEG 2000 references of Pragmatic.Imaging.Codecs.Tests (References/Jpeg2000): J2K codestreams and JP2 files
written by opj_compress (or wrapped by this script around one), and opj_decompress's decode of each. Runs in the image
the Dockerfile beside it builds:

    docker build -t pragmatic-jpeg2000-references scripts/jpeg2000-references
    docker run --rm -v <repository>:/repo pragmatic-jpeg2000-references

The cases cover what the decoder reads: both wavelets, both colour transforms, every code-block style, quality layers,
SOP and EPH markers, image and tile offsets, subsampled components, tiles and tile-parts, precincts, the five progression
orders and progression changes, regions of interest, and the JP2 container with its colour spaces, channel definitions and
palette. A case that exercises a marker is checked to hold it, so an option OpenJPEG ignored never passes for coverage.

A reference is never produced by the code it checks: each one is opj_decompress's output, converted only in container
(PNG to PAM, PGX to PGM). A lossless case is also checked to be the image that was coded, so a
codestream OpenJPEG got wrong never becomes a reference there; a lossy case is OpenJPEG's decode, which the suite compares
with a tolerance of one level."""

import datetime
import json
import pathlib
import struct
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
POC, RGN, PLT, TLM = b'\xff\x5f', b'\xff\x5e', b'\xff\x58', b'\xff\x55'
PRECINCTS = ['-n', '4', '-r', '20,5,1', '-c', '[32,32],[16,16]', '-b', '16,16']

# name: (source, opj_compress options, lossless, what it exercises, markers it must hold)
CASES = {
    'grey-reversible': ('grey', ['-n', '5'], True, 'the 5/3 wavelet, five resolutions', []),
    'grey-no-wavelet': ('grey', ['-n', '1'], True, 'one resolution, no wavelet', []),
    'grey-code-block-16': ('grey', ['-b', '16,16'], True, '16 x 16 code-blocks', []),
    'grey-code-block-modes': ('grey', ['-b', '32,32', '-M', '63'], True,
                              'every code-block style: bypass, reset, restart, vertically causal, predictable termination, segmentation symbols', []),
    'grey-bypass': ('grey', ['-M', '1'], True, 'the arithmetic coding bypass', []),
    'grey-bypass-layers': ('grey', ['-M', '1', '-r', '30,10'], False, 'the bypass in two lossy quality layers', []),
    'grey-layers': ('grey', ['-r', '40,10,1'], True, 'three quality layers, the last lossless', []),
    'grey-sop-eph': ('grey', ['-SOP', '-EPH'], True, 'SOP and EPH markers around each packet header', []),
    'grey-offset': ('grey', ['-d', '13,7'], True, 'an image offset of (13, 7) on the reference grid', []),
    'grey-subsampled': ('grey', ['-s', '2,3'], True, 'a component subsampled by 2 across and 3 down', []),
    'grey-irreversible': ('grey', ['-I', '-q', '36'], False, 'the 9/7 wavelet and scalar quantization', []),
    'grey-tiles': ('grey', ['-t', '64,48'], True, 'tiles of 64 x 48, the last row and column cut by the image', []),
    'grey-tiles-offset': ('grey', ['-t', '50,40', '-d', '13,7', '-T', '5,3'], True,
                          'tiles of 50 x 40 from a tile origin of (5, 3) under an image offset of (13, 7)', []),
    # Not 100 x 80: OpenJPEG 2.5.4 does not decode a lossless tile three samples wide back to the image it coded.
    'grey-tile-parts': ('grey', ['-t', '104,80', '-TP', 'R', '-PLT', '-TLM'], True,
                        'a tile-part per resolution, with packet and tile-part length markers', [PLT, TLM]),
    'grey-precincts': ('grey', ['-c', '[64,64],[32,32]', '-b', '16,16'], True, 'precincts of 64 x 64 and smaller, with 16 x 16 code-blocks', []),
    'grey-roi': ('grey', ['-ROI', 'c=0,U=6'], True, 'a region of interest shifted by 6 bit-planes (maxshift)', [RGN]),
    'grey12-reversible': ('grey12', [], True, '12-bit samples, the 5/3 wavelet', []),
    'grey12-irreversible': ('grey12', ['-I', '-r', '8'], False, '12-bit samples, the 9/7 wavelet', []),
    'rgb-reversible': ('rgb', [], True, 'three components and the reversible colour transform', []),
    'rgb-no-transform': ('rgb', ['-mct', '0'], True, 'three components with no colour transform', []),
    'rgb-irreversible': ('rgb', ['-I', '-r', '12'], False, 'the 9/7 wavelet and the irreversible colour transform', []),
    'rgb-irreversible-tiles': ('rgb', ['-I', '-r', '10', '-t', '64,64'], False, 'the 9/7 wavelet and the colour transform in each of several tiles', []),
    # Tiles count from 1 in -POC; split by resolutions and components, as OpenJPEG 2.5.4 does not decode a split of the
    # layers back to the image it coded.
    'rgb-poc': ('rgb', [*PRECINCTS, '-POC', 'T1=0,0,3,2,3,CPRL/T1=2,0,3,4,1,RPCL/T1=2,1,3,4,3,LRCP'], True,
                'progression order changes: the two lowest resolutions component-first, the others of the first component '
                'resolution-first, then those of the other two layer-first', [POC]),
    'ycc-rlcp': ('ycc', ['-p', 'RLCP', *PRECINCTS], True, 'resolution-layer-component-position order over components subsampled 1x1, 1x2 and 2x2 and precincts', []),
    'ycc-rpcl': ('ycc', ['-p', 'RPCL', *PRECINCTS], True, 'resolution-position-component-layer order over components subsampled 1x1, 1x2 and 2x2 and precincts', []),
    'ycc-pcrl': ('ycc', ['-p', 'PCRL', *PRECINCTS], True, 'position-component-resolution-layer order over components subsampled 1x1, 1x2 and 2x2 and precincts', []),
    'ycc-cprl': ('ycc', ['-p', 'CPRL', *PRECINCTS], True, 'component-position-resolution-layer order over components subsampled 1x1, 1x2 and 2x2 and precincts', []),
    'ycc-rpcl-tiles': ('ycc', ['-p', 'RPCL', *PRECINCTS, '-t', '96,64', '-d', '3,5'], True,
                          'resolution-position-component-layer order in tiles of 96 x 64 under an image offset of (3, 5)', []),
}

# name: (source, how the JP2 is made, lossless, what it exercises)
FILES = {
    'grey-jp2': ('grey', 'opj', True, 'the JP2 container around a greyscale codestream'),
    'rgb-jp2': ('rgb', 'opj', True, 'the JP2 container around an sRGB codestream'),
    'rgba-jp2': ('rgba', 'opj', True, 'an opacity channel named by a channel definition box'),
    'palette-jp2': ('index', 'palette', True, 'a 4-bit index component mapped through a palette of 16 colours (pclr, cmap)'),
    'sycc-jp2': ('yuv420', 'sycc', False, 'the sYCC colour space over 4:2:0 components, which opj_decompress converts to RGB'),
}

PALETTE = [(i * 17, 255 - i * 17, (i * 53) % 256) for i in range(16)]


def sources():
    with Image.open(PHOTOGRAPHS / 'coffee.png') as photo:
        rgb = np.asarray(photo.convert('RGB'))[120:271, 200:403]
    grey = np.asarray(Image.fromarray(rgb).convert('L'))
    height, width = grey.shape
    # Even sizes: opj_compress reads width * height / (dx * dy) samples of each raw plane, not the rounded-up size.
    ycbcr = np.asarray(Image.fromarray(rgb).convert('YCbCr'))[:height // 2 * 2, :width // 2 * 2]

    def halved(k, across, down):
        height, width = ycbcr.shape[:2]
        size = ((width + across - 1) // across, (height + down - 1) // down)
        return np.asarray(Image.fromarray(ycbcr[:, :, k]).resize(size, Image.BOX))

    chroma = [halved(1, 2, 2), halved(2, 2, 2)]
    # Not 4:2:0: opj_decompress converts three components whose second is halved across from sYCC to RGB.
    mixed = [halved(1, 1, 2), halved(2, 2, 2)]
    alpha = (np.mgrid[0:height, 0:width][1] * 255 // (width - 1)).astype(np.uint8)
    y, x = np.mgrid[0:61, 0:97]
    rng = np.random.default_rng(993)
    grey12 = ((x * 4095 // 96 + y * 37 + rng.integers(0, 200, size=x.shape)) % 4096).astype(np.uint16)
    return {
        'grey': [grey], 'rgb': [rgb[:, :, k] for k in range(3)], 'rgba': [*(rgb[:, :, k] for k in range(3)), alpha],
        'grey12': [grey12], 'yuv420': [ycbcr[:, :, 0], *chroma], 'ycc': [ycbcr[:, :, 0], *mixed], 'index': [grey >> 4],
    }


MAXVAL = {'grey12': 4095, 'index': 15}


def write_source(path, planes, maxval):
    """The image as opj_compress reads it: a PGM or PPM, a PNG with alpha, or raw planes for components of other sizes."""
    if len(planes) == 4:
        Image.fromarray(np.dstack(planes), 'RGBA').save(path.with_suffix('.png'))
        return path.with_suffix('.png'), []
    if any(p.shape != planes[0].shape for p in planes):
        raw = path.with_suffix('.raw')
        raw.write_bytes(b''.join(p.astype(np.uint8).tobytes() for p in planes))
        height, width = planes[0].shape
        steps = ':'.join(f'{round(width / p.shape[1])}x{round(height / p.shape[0])}' for p in planes)
        # The colour transform needs components of one size.
        return raw, ['-F', f'{width},{height},{len(planes)},8,u@{steps}', '-mct', '0']
    pixels = planes[0] if len(planes) == 1 else np.dstack(planes)
    pnm = path.with_suffix('.ppm' if len(planes) == 3 else '.pgm')
    write_pnm(pnm, pixels, maxval)
    return pnm, []


def write_pnm(path, pixels, maxval):
    magic = b'P6' if pixels.ndim == 3 else b'P5'
    height, width = pixels.shape[:2]
    data = pixels.astype('>u2' if maxval > 255 else np.uint8).tobytes()
    path.write_bytes(magic + f'\n{width} {height}\n{maxval}\n'.encode() + data)


def write_pam(path, pixels):
    height, width, depth = pixels.shape
    header = f'P7\nWIDTH {width}\nHEIGHT {height}\nDEPTH {depth}\nMAXVAL 255\nTUPLTYPE RGB_ALPHA\nENDHDR\n'
    path.write_bytes(header.encode() + pixels.astype(np.uint8).tobytes())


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


def read_pgx(path):
    """An unsigned 8-bit PGX, as opj_decompress writes one per component: 'PG ML + 8 width height', a newline, the samples."""
    data = path.read_bytes()
    header_end = data.index(b'\n')
    fields = data[:header_end].split()
    if fields[1] != b'ML' or fields[2] != b'+' or fields[3] != b'8':
        raise SystemExit(f'{path.name}: a PGX other than unsigned 8-bit: {data[:header_end]!r}')
    width, height = int(fields[4]), int(fields[5])
    return np.frombuffer(data, dtype=np.uint8, count=width * height, offset=header_end + 1).reshape(height, width)


def decode(stream, name, planes, work):
    """opj_decompress's decode of stream into OUT, as the files the suite reads; returns them and the planes they hold."""
    if len(planes) == 4:
        png = work / (name + '.png')
        subprocess.run(['opj_decompress', '-i', str(stream), '-o', str(png)], check=True, capture_output=True)
        with Image.open(png) as image:
            pixels = np.asarray(image.convert('RGBA'))
        write_pam(OUT / (name + '.pam'), pixels)
        return [OUT / (name + '.pam')], [pixels[:, :, k] for k in range(4)]
    if any(p.shape != planes[0].shape for p in planes):
        # PGX, one file per component: opj_decompress writes raw planes only for components of one size.
        subprocess.run(['opj_decompress', '-i', str(stream), '-o', str(work / (name + '.pgx'))], check=True, capture_output=True)
        files, back = [], []
        for c in range(len(planes)):
            component = read_pgx(work / f'{name}_{c}.pgx')
            files.append(OUT / f'{name}.c{c}.pgm')
            write_pnm(files[-1], component, 255)
            back.append(component)
        return files, back
    suffix = '.ppm' if len(planes) == 3 else '.pgm'
    decoded = OUT / (name + suffix)
    subprocess.run(['opj_decompress', '-i', str(stream), '-o', str(decoded)], check=True, capture_output=True)
    pixels, _ = read_pnm(decoded)
    return [decoded], [pixels] if pixels.ndim == 2 else [pixels[:, :, k] for k in range(3)]


def header_markers(data):
    """The markers of the main and tile-part headers: packet data may hold any two bytes, so they are walked, not searched."""
    markers, position = set(), 2
    while position + 4 <= len(data):
        marker = data[position:position + 2]
        markers.add(marker)
        if marker == b'\xff\x90':
            psot = struct.unpack('>I', data[position + 6:position + 10])[0]
            cursor = position + 12
            while data[cursor:cursor + 2] != b'\xff\x93':
                markers.add(data[cursor:cursor + 2])
                cursor += 2 + struct.unpack('>H', data[cursor + 2:cursor + 4])[0]
            if psot == 0:
                break
            position += psot
        elif marker == b'\xff\xd9':
            break
        else:
            position += 2 + struct.unpack('>H', data[position + 2:position + 4])[0]
    return markers


def box(kind, payload):
    return struct.pack('>I', 8 + len(payload)) + kind + payload


def wrap(codestream, width, height, components, colour, extra=b''):
    """A JP2 file around codestream (ISO/IEC 15444-1 Annex I): signature, file type, header with colour, and the codestream."""
    ihdr = box(b'ihdr', struct.pack('>IIHBBBB', height, width, components, 7, 7, 0, 0))
    colr = box(b'colr', bytes([1, 0, 0]) + struct.pack('>I', colour))
    return (box(b'jP  ', b'\r\n\x87\n') + box(b'ftyp', b'jp2 ' + struct.pack('>I', 0) + b'jp2 ')
            + box(b'jp2h', ihdr + colr + extra) + box(b'jp2c', codestream))


def make_file(name, how, planes, maxval, work):
    """The JP2 file of a case: opj_compress's own, or this script's boxes around opj_compress's codestream."""
    target = OUT / (name + '.jp2')
    source, options = write_source(work / name, planes, maxval)
    if how == 'opj':
        subprocess.run(['opj_compress', '-i', str(source), '-o', str(target), *options], check=True, capture_output=True)
        return 'opj_compress'
    codestream = work / (name + '.j2k')
    subprocess.run(['opj_compress', '-i', str(source), '-o', str(codestream), *options], check=True, capture_output=True)
    height, width = planes[0].shape
    if how == 'palette':
        pclr = box(b'pclr', struct.pack('>HB', len(PALETTE), 3) + bytes([7, 7, 7]) + bytes(v for entry in PALETTE for v in entry))
        cmap = box(b'cmap', b''.join(struct.pack('>HBB', 0, 1, k) for k in range(3)))
        target.write_bytes(wrap(codestream.read_bytes(), width, height, 1, 16, pclr + cmap))
        return 'opj_compress, wrapped by the script with a palette (pclr) and component mapping (cmap)'
    target.write_bytes(wrap(codestream.read_bytes(), width, height, 3, 18))
    return 'opj_compress, wrapped by the script with the sYCC colour space'


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for pattern in ('*.j2k', '*.jp2', '*.pgm', '*.ppm', '*.pam'):
        for old in OUT.glob(pattern):
            old.unlink()
    # 'openjpeg-tools-2.5.4-r1 x86_64 ...': apk info -v prints the description, not the version.
    tool = subprocess.run(['apk', 'list', '-I', 'openjpeg-tools'], capture_output=True, text=True, check=True).stdout.split()[0]
    if not tool.startswith('openjpeg-tools-2.'):
        raise SystemExit(f'the OpenJPEG tools report no version: {tool!r}')
    images = sources()
    entries = {}

    def record(stream, files, source, produced, lossless):
        is_coffee = source != 'grey12'
        as_what = {'grey': ', as luma', 'rgba': ', with an alpha ramp drawn by the script', 'yuv420': ', its first 150 rows and 202 columns as YCbCr with the chroma halved both ways',
                   'ycc': ', its first 150 rows and 202 columns as YCbCr with Cb halved down and Cr halved both ways',
                   'index': ', as luma reduced to 16 levels'}.get(source, '')
        origin = COFFEE + as_what if is_coffee else 'synthetic, drawn by the script'
        licence = COFFEE_LICENCE if is_coffee else 'none needed: drawn by the script'
        entries[stream.name] = {'origin': origin, 'licence': licence, 'producedBy': produced, 'date': TODAY}
        for file in files:
            entries[file.name] = {
                'origin': stream.name,
                'licence': licence,
                'producedBy': f'{tool}: opj_decompress' + (', checked by the script to be the image coded' if lossless else ''),
                'lossless': lossless,
                'date': TODAY,
            }

    with tempfile.TemporaryDirectory() as work:
        work = pathlib.Path(work)
        for name, (source, options, lossless, what, markers) in CASES.items():
            planes = images[source]
            original, read_options = write_source(work / name, planes, MAXVAL.get(source, 255))
            stream = OUT / (name + '.j2k')
            subprocess.run(['opj_compress', '-i', str(original), '-o', str(stream), *read_options, *options], check=True, capture_output=True)
            for marker in markers:
                if marker not in header_markers(stream.read_bytes()):
                    raise SystemExit(f'{name}: opj_compress did not write the marker {marker.hex()} the case is for')
            files, back = decode(stream, name, planes, work)
            if lossless and not all(np.array_equal(b, p) for b, p in zip(back, planes)):
                raise SystemExit(f'{name}: OpenJPEG does not decode the lossless codestream to the image coded')
            record(stream, files, source, f'{tool}: opj_compress {" ".join(options)}'.rstrip() + f', {what}', lossless)

        for name, (source, how, lossless, what) in FILES.items():
            planes = images[source]
            produced = make_file(name, how, planes, MAXVAL.get(source, 255), work)
            stream = OUT / (name + '.jp2')
            files, back = decode(stream, name, [np.zeros((1, 1))] * 3 if how in ('palette', 'sycc') else planes, work)
            if how == 'palette':
                expected = np.array(PALETTE, dtype=np.uint8)[planes[0]]
                if not all(np.array_equal(back[k], expected[:, :, k]) for k in range(3)):
                    raise SystemExit(f'{name}: OpenJPEG does not map the indices through the palette')
            elif lossless and not all(np.array_equal(b, p) for b, p in zip(back, planes)):
                raise SystemExit(f'{name}: OpenJPEG does not decode the lossless file to the image coded')
            record(stream, files, source, f'{tool}: {produced}, {what}', lossless)

    manifest = {
        'about': 'Every reference in this directory, with what produced it. Regenerate with scripts/jpeg2000-references '
                 '(its Dockerfile); a reference is never produced by the code it checks.',
        'references': dict(sorted(entries.items())),
    }
    (OUT / 'references.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8', newline='\n')


main()
