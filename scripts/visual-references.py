"""Regenerates the reference artefacts of the visual tests, and their manifest entries, from the tools
recorded for them.

    python -I scripts/visual-references.py photographs   # the photographs Pragmatic.Imaging.Tests encodes
    python -I scripts/visual-references.py metrics       # the image pairs and the values the metrics are held to
    python -I scripts/visual-references.py webp          # WebP files libwebp wrote, for the managed decoder
    python -I scripts/visual-references.py bmp           # the BMP Suite's files, for the managed BMP decoder
    python -I scripts/visual-references.py gif           # GIF files Pillow wrote, for the managed GIF decoder
    python -I scripts/visual-references.py tiff          # libtiff's test images and TIFF files made here, for the managed TIFF decoder
    python -I scripts/visual-references.py ccitt         # fax streams libtiff coded, for the core's CCITT decoder
    python -I scripts/visual-references.py jpeg          # JPEG files libjpeg-turbo wrote, one of each kind the managed decoder reads
    python -I scripts/visual-references.py jpeg-kinds    # arithmetic, 12-bit, CMYK and YCCK JPEG from libjpeg-turbo's tools (needs Docker)
    python -I scripts/visual-references.py icc           # ICC profiles, and charts LittleCMS converted, for the colour engine
    python -I scripts/visual-references.py exif          # ExifTool's test images, and what ExifTool reads from them
    python -I scripts/visual-references.py exif-written  # what ExifTool reads from the EXIF Pragmatic.Imaging writes
    python -I scripts/visual-references.py xmp           # ExifTool's XMP test images and packets, and what it reads from them
    python -I scripts/visual-references.py xmp-written   # what ExifTool reads from the XMP Pragmatic.Imaging writes
    python -I scripts/visual-references.py iptc          # ExifTool's IPTC test images, files it writes, and what it reads
    python -I scripts/visual-references.py iptc-written  # what ExifTool reads from the IPTC Pragmatic.Imaging writes
    python -I scripts/visual-references.py webp-written  # what ExifTool reads from the EXIF and XMP Pragmatic.Imaging writes into WebP
    python -I scripts/visual-references.py tiff-written  # what ExifTool reads from the EXIF, XMP and IPTC Pragmatic.Imaging writes into TIFF
    python -I scripts/visual-references.py operations    # tone and geometry applied to the photographs by NumPy, SciPy, scikit-image and Pillow
    python -I scripts/visual-references.py analysis      # the photographs' histograms by NumPy and their hashes by ImageHash
    python -I scripts/visual-references.py placeholders  # BlurHash and ThumbHash by their reference implementations (needs Node)
    python -I scripts/visual-references.py smartcrop     # where libvips's smartcrop puts each crop, by entropy and by attention
    python -I scripts/visual-references.py fonts         # DejaVu Sans from matplotlib, and a CFF font fontTools made from it
    python -I scripts/visual-references.py pdf-fonts     # a Type 1 program and a CFF font with seac fontTools made from DejaVu Sans
    python -I scripts/visual-references.py formats       # ICO/CUR, TGA, PBM/PGM/PPM and QOI files, and Pillow's reading of each
    python -I scripts/visual-references.py animations    # animated GIFs Pillow wrote, each frame as Pillow composes it, and their timing
    python -I scripts/visual-references.py svg           # resvg's test suite: SVG files and the images renderers are held to
    python -I scripts/visual-references.py mupdf-pages   # the PDF reference set, and each page as MuPDF draws it (needs Docker)

Needs scikit-image, Pillow and NumPy (pip install scikit-image pillow, in a virtual environment: docs/TESTING.md,
"Images and PDF pages, compared visually"); `fonts` needs fontTools and matplotlib too; `metrics` also downloads the CIEDE2000 test data from scikit-image's
repository at the tag of the installed version.

The rule this exists for: a reference is never produced by the code it checks. Every file written here
comes from scikit-image, Pillow, NumPy, LittleCMS or ExifTool, never from a Pragmatic assembly, and the manifest
beside it (`references.json`) says which tool, which version and what was done. The `*-written` commands run Pragmatic
code to have ExifTool read what it writes, and commit only ExifTool's reading (see exif-written). No test runs this script: a
regenerated reference is a change to commit, and shows up in the diff of the pull request.
"""
import datetime
import json
import shutil
import sys
import urllib.request
from pathlib import Path

import numpy as np
import PIL
import skimage
from PIL import Image, ImageFilter, features
from skimage import color, data, metrics

ROOT = Path(__file__).resolve().parent.parent
PHOTOGRAPHS = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Photographs'
OPERATIONS = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Operations'
METRICS = ROOT / 'shared' / 'VisualTesting.Tests' / 'References'
WEBP = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'WebP'
BMP = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Bmp'
GIF = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Gif'
TIFF = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Tiff'
CCITT = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'Ccitt'
JPEG = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'Jpeg'
ICC = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Icc'
EXIF = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Exif'
XMP = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Xmp'
IPTC = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Iptc'
ANALYSIS = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Analysis'
PLACEHOLDERS = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'Placeholders'
SMARTCROP = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'References' / 'SmartCrop'
FONTS = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'Fonts'
ICO = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'Ico'
TGA = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'Tga'
PNM = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'Pnm'
QOI = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'Qoi'
ANIMATION = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'Animation'
SVG = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Codecs.Tests' / 'References' / 'Svg'
TODAY = datetime.date.today().isoformat()
TOOLS = f'scikit-image {skimage.__version__}, Pillow {PIL.__version__}, NumPy {np.__version__}'
SKIMAGE_DATA = Path(data.__file__).parent

# Each photograph with the licence its own docstring in skimage.data states, quoted.
SOURCES = {
    'astronaut': ('astronaut.png', 'NASA, the astronaut Eileen Collins',
                  'Public domain: "No known copyright restrictions, released into the public domain."'),
    'coffee': ('coffee.png', 'Rachel Michetti, courtesy of Pikolo Espresso Bar',
               'CC0: "No copyright restrictions. CC0 by the photographer (Rachel Michetti)."'),
    'chelsea': ('chelsea.png', 'Stefan van der Walt',
                'CC0: "No copyright restrictions. CC0 by the photographer (Stefan van der Walt)."'),
    'rocket': ('rocket.jpg', 'SpaceX, the launch of DSCOVR on Falcon 9',
               'Public domain: "The image was captured by SpaceX and released in the public domain."'),
}


def write_manifest(directory, entries):
    manifest = {
        'about': 'Every reference in this directory, with what produced it. Regenerate with '
                 'scripts/visual-references.py; a reference is never produced by the code it checks.',
        'references': dict(sorted(entries.items())),
    }
    (directory / 'references.json').write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')


def read_manifest(directory):
    path = directory / 'references.json'
    return json.loads(path.read_text(encoding='utf-8'))['references'] if path.exists() else {}


def photographs():
    PHOTOGRAPHS.mkdir(parents=True, exist_ok=True)
    entries = {}
    for name, (file, author, licence) in SOURCES.items():
        source = SKIMAGE_DATA / file
        target = PHOTOGRAPHS / f'{name}.png'
        if source.suffix == '.png':
            shutil.copyfile(source, target)
            how = f'copied byte for byte from skimage/data/{file}'
        else:
            Image.open(source).convert('RGB').save(target, optimize=True)
            how = f'skimage/data/{file} decoded by Pillow and written as PNG (the source is itself a JPEG)'
        entries[target.name] = {
            'origin': f'scikit-image {skimage.__version__}, skimage.data.{name}: {author}',
            'licence': licence,
            'producedBy': f'scripts/visual-references.py photographs, {TOOLS}: {how}',
            'date': TODAY,
        }
    write_manifest(PHOTOGRAPHS, entries)


def luma(rgb):
    """Rec. 601 luma, the weights JPEG uses, in floating point over 0..255."""
    rgb = rgb.astype(np.float64)
    return 0.299 * rgb[..., 0] + 0.587 * rgb[..., 1] + 0.114 * rgb[..., 2]


def ssim(a, b):
    return float(metrics.structural_similarity(a, b, data_range=255, gaussian_weights=True, sigma=1.5,
                                               use_sample_covariance=False))


def measure(reference, distorted):
    """What the C# metrics are held to, each computed by scikit-image or NumPy."""
    difference = np.abs(reference.astype(np.int32) - distorted.astype(np.int32))
    delta_e = color.deltaE_ciede2000(color.rgb2lab(reference), color.rgb2lab(distorted))
    return {
        'maxAbsolute': [int(difference[..., c].max()) for c in range(3)],
        'meanAbsolute': [float(difference[..., c].mean()) for c in range(3)],
        'psnr': float(metrics.peak_signal_noise_ratio(reference, distorted, data_range=255)),
        'ssimLuma': ssim(luma(reference), luma(distorted)),
        'ssimChannels': [ssim(reference[..., c].astype(np.float64), distorted[..., c].astype(np.float64)) for c in range(3)],
        'deltaE2000Mean': float(delta_e.mean()),
        'deltaE2000Max': float(delta_e.max()),
    }


def metric_fixtures():
    METRICS.mkdir(parents=True, exist_ok=True)
    entries = {}
    values = {}
    # Two crops of 128 x 128: skin and hair, then porcelain against wood grain.
    crops = {'astronaut-face': (data.astronaut(), 100, 160), 'coffee-texture': (data.coffee(), 150, 230)}
    rng = np.random.default_rng(1014)
    for name, (image, top, left) in crops.items():
        original = np.ascontiguousarray(image[top:top + 128, left:left + 128, :3])
        source = name.split('-')[0]
        variants = {'original': original}

        pil = Image.fromarray(original)
        jpeg_path = METRICS / f'{name}.jpeg-q25.jpg'
        pil.save(jpeg_path, quality=25)
        variants['jpeg-q25'] = np.asarray(Image.open(jpeg_path).convert('RGB'))
        jpeg_path.unlink()
        variants['blur'] = np.asarray(pil.filter(ImageFilter.GaussianBlur(radius=1.5)))
        noise = rng.integers(-12, 13, size=original.shape)
        variants['noise'] = np.clip(original.astype(np.int32) + noise, 0, 255).astype(np.uint8)

        how = {
            'original': f'a 128 x 128 crop at row {top}, column {left} of skimage.data.{source}',
            'jpeg-q25': 'the original encoded by Pillow as JPEG at quality 25, then decoded by Pillow',
            'blur': 'the original through Pillow ImageFilter.GaussianBlur(radius=1.5)',
            'noise': 'the original plus NumPy default_rng(1014).integers(-12, 13) per sample, clipped to 0..255',
        }
        for variant, pixels in variants.items():
            file = f'{name}.{variant}.png'
            Image.fromarray(pixels).save(METRICS / file)
            entries[file] = {
                'origin': f'scikit-image {skimage.__version__}, skimage.data.{source}',
                'licence': SOURCES[source][2],
                'producedBy': f'scripts/visual-references.py metrics, {TOOLS}: {how[variant]}',
                'date': TODAY,
            }
            if variant != 'original':
                values[f'{name}.original.png|{file}'] = measure(original, pixels)

    (METRICS / 'metrics.json').write_text(json.dumps({
        'about': 'The value of every metric on every pair, computed by the tools named here, which the C# metrics must match.',
        'tools': TOOLS,
        'luma': 'Rec. 601: 0.299 R + 0.587 G + 0.114 B',
        'ssim': 'skimage.metrics.structural_similarity(data_range=255, gaussian_weights=True, sigma=1.5, use_sample_covariance=False)',
        'psnr': 'skimage.metrics.peak_signal_noise_ratio(data_range=255), over the three channels',
        'deltaE2000': 'skimage.color.deltaE_ciede2000 over skimage.color.rgb2lab (D65, 2 degrees)',
        'pairs': values,
    }, indent=2) + '\n', encoding='utf-8')
    entries['metrics.json'] = {
        'origin': 'computed on the image pairs in this directory',
        'licence': 'derived values, no licence of their own',
        'producedBy': f'scripts/visual-references.py metrics, {TOOLS}',
        'date': TODAY,
    }

    tag = f'v{skimage.__version__}'
    url = f'https://raw.githubusercontent.com/scikit-image/scikit-image/{tag}/tests/skimage/color/ciede2000_test_data.txt'
    with urllib.request.urlopen(url) as response:
        (METRICS / 'ciede2000_test_data.txt').write_bytes(response.read())
    entries['ciede2000_test_data.txt'] = {
        'origin': 'G. Sharma, W. Wu, E. N. Dalal, "The CIEDE2000 Color-Difference Formula: Implementation Notes, '
                  'Supplementary Test Data, and Mathematical Observations", Color Research and Application 30(1), 2005; '
                  f'as transcribed by scikit-image at {tag}, tests/skimage/color/ciede2000_test_data.txt',
        'licence': 'published test data; the transcription is part of scikit-image, BSD-3-Clause',
        'producedBy': f'scripts/visual-references.py metrics: downloaded from {url}',
        'date': TODAY,
    }
    write_manifest(METRICS, entries)


def webp_files():
    """WebP files libwebp wrote, through Pillow, for the managed decoder to read: every mode of the format the
    encoder reaches through Pillow's options, on crops of the photographs and on synthetic images."""
    WEBP.mkdir(parents=True, exist_ok=True)
    for old in WEBP.glob('*.webp'):
        old.unlink()
    entries = {}
    libwebp = features.version('webp')
    tools = f'Pillow {PIL.__version__} with libwebp {libwebp}, NumPy {np.__version__}'

    def save(file, image, how, source=None, **options):
        image.save(WEBP / file, 'WEBP', **options)
        settings = ', '.join(f'{key}={value!r}' for key, value in sorted(options.items()) if key not in ('append_images', 'exif'))
        entries[file] = {
            'origin': f'scikit-image {skimage.__version__}, skimage.data.{source}' if source else 'synthetic, made by the script',
            'licence': SOURCES[source][2] if source else 'no licence needed: generated pixels',
            'producedBy': f'scripts/visual-references.py webp, {tools}: {how}, saved with {settings}',
            'date': TODAY,
        }

    # Crops of an odd size, so the last macroblock row and column are partial.
    crops = {
        'astronaut': Image.fromarray(data.astronaut()[60:211, 140:343]),
        'coffee': Image.fromarray(data.coffee()[120:271, 200:403]),
        'chelsea': Image.fromarray(data.chelsea()[40:191, 100:303]),
    }
    for name, crop in crops.items():
        how = f'a 203 x 151 crop of skimage.data.{name}'
        for quality in (20, 75, 95):
            save(f'lossy-{name}-q{quality}.webp', crop, how, name, quality=quality, method=4)
        for method in (0, 6):
            save(f'lossless-{name}-m{method}.webp', crop, how, name, lossless=True, method=method)
    save('lossy-coffee-m0.webp', crops['coffee'], 'a 203 x 151 crop of skimage.data.coffee', 'coffee', quality=60, method=0)
    save('lossy-coffee-m6.webp', crops['coffee'], 'a 203 x 151 crop of skimage.data.coffee', 'coffee', quality=60, method=6)

    # Alpha over a photograph: a radial ramp, and a hard-edged disc that is fully transparent.
    rgb = np.asarray(crops['chelsea'])
    yy, xx = np.mgrid[0:rgb.shape[0], 0:rgb.shape[1]]
    ramp = np.clip(255 - np.hypot(yy - 75, xx - 100) * 2.2, 0, 255).astype(np.uint8)
    ramp[np.hypot(yy - 40, xx - 160) < 18] = 0
    rgba = Image.fromarray(np.dstack([rgb, ramp]))
    how = 'the chelsea crop with a radial alpha ramp and a transparent disc'
    save('lossy-alpha-q75.webp', rgba, how, 'chelsea', quality=75, alpha_quality=100)
    save('lossy-alpha-aq40.webp', rgba, how, 'chelsea', quality=75, alpha_quality=40)
    save('lossless-alpha.webp', rgba, how, 'chelsea', lossless=True)
    save('lossless-alpha-exact.webp', rgba, how + ', the colour under alpha 0 kept', 'chelsea', lossless=True, exact=True)

    # Few colours, so the encoder indexes them: 2, 4 and 16 colours pack 8, 4 and 2 pixels per byte.
    rng = np.random.default_rng(853)
    for colours in (2, 4, 16, 200):
        palette = rng.integers(0, 256, size=(colours, 4), dtype=np.uint8)
        palette[:, 3] = 255 if colours != 16 else palette[:, 3]
        index = (np.add.outer(np.arange(67) // 5, np.arange(45) // 3) + rng.integers(0, 2, size=(67, 45))) % colours
        save(f'lossless-palette-{colours}.webp', Image.fromarray(palette[index]),
             f'a 45 x 67 pattern over {colours} random colours, NumPy default_rng(853)', lossless=True)

    gradient = np.dstack([np.tile(np.arange(256, dtype=np.uint8), (64, 1)),
                          np.tile(np.arange(64, dtype=np.uint8)[:, None] * 4, (1, 256)),
                          np.full((64, 256), 128, np.uint8)])
    save('lossless-gradient.webp', Image.fromarray(gradient), 'a 256 x 64 two-way ramp', lossless=True)
    save('lossy-gradient.webp', Image.fromarray(gradient), 'a 256 x 64 two-way ramp', quality=50)

    # The smallest images, and one row or one column.
    for width, height in ((1, 1), (13, 1), (1, 13), (31, 13)):
        tile = Image.fromarray(rng.integers(0, 256, size=(height, width, 3), dtype=np.uint8))
        how = f'{width} x {height} random pixels, NumPy default_rng(853)'
        save(f'lossy-{width}x{height}.webp', tile, how, quality=80)
        save(f'lossless-{width}x{height}.webp', tile, how, lossless=True)

    # Metadata in the extended container, which the decoder steps over.
    exif = Image.Exif()
    exif[0x0112] = 6
    exif[0x010F] = 'Pragmatic'
    save('lossy-exif.webp', crops['astronaut'], 'the astronaut crop with an EXIF block (orientation 6)', 'astronaut',
         quality=75, exif=exif.tobytes())

    # Animations: the first frame is the image; later frames change a corner.
    base = crops['coffee']
    frames = [base]
    for shift in (1, 2):
        frame = np.asarray(base).copy()
        frame[10:60, 10:90] = np.roll(frame[10:60, 10:90], shift * 17, axis=1)
        frames.append(Image.fromarray(frame))
    how = 'three frames: the coffee crop, then two with a shifted rectangle'
    save('animated-lossy.webp', frames[0], how, 'coffee', save_all=True, append_images=frames[1:], duration=100, loop=0, quality=70)
    save('animated-lossless.webp', frames[0], how, 'coffee', save_all=True, append_images=frames[1:], duration=100, loop=0, lossless=True)
    translucent = [Image.fromarray(np.dstack([np.asarray(f), ramp])) for f in frames]
    save('animated-alpha.webp', translucent[0], how + ', with the chelsea alpha ramp', 'coffee', save_all=True,
         append_images=translucent[1:], duration=80, loop=2, quality=70, background=(255, 0, 0, 255))
    # Every alpha from 0 to 255 over white, in the first frame of an animation: a decoder that blends the
    # first frame onto its transparent canvas, instead of writing it, rounds the colour of the faint ones.
    faint = np.zeros((16, 16, 4), np.uint8)
    faint[..., :3] = 255
    faint[..., 3] = np.arange(256, dtype=np.uint8).reshape(16, 16)
    second = faint.copy()
    second[0:4, 0:4] = (0, 0, 255, 255)
    save('animated-translucent.webp', Image.fromarray(faint), 'two 16 x 16 frames: white at every alpha, then a blue corner',
         save_all=True, append_images=[Image.fromarray(second)], duration=100, lossless=True, exact=True)
    write_manifest(WEBP, entries)


BMP_SUITE = 'https://entropymine.com/jason/bmpsuite/releases/bmpsuite-2.8.zip'
# Their embedded ICC profiles are the one part of the suite its readme leaves out of the public domain.
BMP_WITH_EMBEDDED_PROFILES = {'rgb24prof.bmp', 'rgb24prof2.bmp'}


def bmp_files():
    """Jason Summers' BMP Suite 2.8, the files of its "good" and "questionable" sets, copied byte for byte: the
    decoder is held to what the native library made of each, the ones it refused included."""
    import io
    import zipfile
    BMP.mkdir(parents=True, exist_ok=True)
    for old in BMP.glob('*.bmp'):
        old.unlink()
    with urllib.request.urlopen(BMP_SUITE) as response:
        archive = zipfile.ZipFile(io.BytesIO(response.read()))
    entries = {}
    for member in sorted(archive.namelist()):
        parts = Path(member).parts
        if len(parts) != 3 or parts[1] not in ('g', 'q') or not member.endswith('.bmp'):
            continue
        name = parts[2]
        if name in BMP_WITH_EMBEDDED_PROFILES:
            continue
        (BMP / name).write_bytes(archive.read(member))
        entries[name] = {
            'origin': f'BMP Suite 2.8 by Jason Summers, {parts[1]}/{name}, {BMP_SUITE}',
            'licence': 'Public domain: "Image files generated by this program are not covered by this license, and are '
                       'in the public domain (except for the embedded ICC profiles)." (readme.txt); the files with an '
                       'embedded profile are left out',
            'producedBy': 'scripts/visual-references.py bmp: copied byte for byte from the release archive',
            'date': TODAY,
        }
    write_manifest(BMP, entries)


def gif_files():
    """GIF files Pillow wrote, for the managed decoder to read as the native library read them: palettes of 2 to 256
    colours, interlaced and not, transparency, a local colour table, a comment, the smallest sizes and an animation."""
    GIF.mkdir(parents=True, exist_ok=True)
    for old in GIF.glob('*.gif'):
        old.unlink()
    entries = {}
    tools = f'Pillow {PIL.__version__}, NumPy {np.__version__}'

    def save(file, image, how, source=None, **options):
        image.save(GIF / file, 'GIF', **options)
        settings = ', '.join(f'{key}={value!r}' for key, value in sorted(options.items()) if key != 'append_images')
        entries[file] = {
            'origin': f'scikit-image {skimage.__version__}, skimage.data.{source}' if source else 'synthetic, made by the script',
            'licence': SOURCES[source][2] if source else 'no licence needed: generated pixels',
            'producedBy': f'scripts/visual-references.py gif, {tools}: {how}' + (f', saved with {settings}' if settings else ''),
            'date': TODAY,
        }

    crops = {
        'astronaut': Image.fromarray(data.astronaut()[60:211, 140:343]),
        'coffee': Image.fromarray(data.coffee()[120:271, 200:403]),
        'chelsea': Image.fromarray(data.chelsea()[40:191, 100:303]),
    }
    for name, crop in crops.items():
        how = f'a 203 x 151 crop of skimage.data.{name}, reduced to 256 colours by Pillow'
        paletted = crop.quantize(256)
        save(f'{name}.gif', paletted, how, name, interlace=False)
        save(f'{name}-interlaced.gif', paletted, how, name, interlace=True)
    save('coffee-local-table.gif', crops['coffee'].quantize(64), 'the coffee crop in 64 colours', 'coffee', include_color_table=True,
         interlace=False)
    save('coffee-comment.gif', crops['coffee'].quantize(32), 'the coffee crop in 32 colours', 'coffee', comment=b'Pragmatic', interlace=False)

    # Transparency: the chelsea crop with a hard-edged transparent disc.
    rgb = np.asarray(crops['chelsea'])
    yy, xx = np.mgrid[0:rgb.shape[0], 0:rgb.shape[1]]
    alpha = np.where(np.hypot(yy - 75, xx - 100) < 40, 0, 255).astype(np.uint8)
    save('chelsea-transparent.gif', Image.fromarray(np.dstack([rgb, alpha])), 'the chelsea crop with a transparent disc', 'chelsea',
         interlace=False)

    # Few colours, so the minimum code size is 2, 2, 4 and 8.
    rng = np.random.default_rng(855)
    for colours in (2, 4, 16, 200):
        palette = rng.integers(0, 256, size=(colours, 3), dtype=np.uint8)
        index = (np.add.outer(np.arange(67) // 5, np.arange(45) // 3) + rng.integers(0, 2, size=(67, 45))) % colours
        save(f'palette-{colours}.gif', Image.fromarray(palette[index]),
             f'a 45 x 67 pattern over {colours} random colours, NumPy default_rng(855)', interlace=False)

    # The smallest images, one row and one column: under 16 pixels a side Pillow never interlaces.
    for width, height in ((1, 1), (13, 1), (1, 13), (31, 13)):
        tile = Image.fromarray(rng.integers(0, 256, size=(height, width, 3), dtype=np.uint8))
        save(f'random-{width}x{height}.gif', tile, f'{width} x {height} random pixels, NumPy default_rng(855)')

    # An animation: the first frame is the image; Pillow writes the later ones as smaller changed regions.
    base = np.asarray(crops['coffee'].quantize(128).convert('RGB'))
    frames = [Image.fromarray(base)]
    for shift in (1, 2):
        frame = base.copy()
        frame[10:60, 10:90] = np.roll(frame[10:60, 10:90], shift * 17, axis=1)
        frames.append(Image.fromarray(frame))
    save('animated.gif', frames[0], 'three frames: the coffee crop in 128 colours, then two with a shifted rectangle', 'coffee',
         save_all=True, append_images=frames[1:], duration=100, loop=0, interlace=False)
    write_manifest(GIF, entries)


LIBTIFF_RELEASE = 'https://download.osgeo.org/libtiff/tiff-4.7.1.tar.gz'
LIBTIFF_RELEASE_SHA256 = 'f698d94f3103da8ca7438d84e0344e453fe0ba3b7486e04c5bf7a9a3fabe9b69'
LIBTIFF_LICENCE = ('libtiff\'s licence, LICENSE-libtiff.md beside the files: "Permission to use, copy, modify, distribute, and sell '
                   'this software and its documentation for any purpose is hereby granted without fee"')
LIBTIFF_FILES = [
    '32bpp-None-jpeg.tiff', '32bpp-None.tiff', 'custom_dir_EXIF_GPS.tiff', 'deflate-last-strip-extra-data.tiff',
    'logluv-3c-16b.tiff', 'lzw-single-strip.tiff', 'minisblack-1c-16b.tiff', 'minisblack-1c-8b.tiff',
    'minisblack-2c-8b-alpha.tiff', 'miniswhite-1c-1b.tiff', 'ojpeg_chewey_subsamp21_multi_strip.tiff',
    'ojpeg_single_strip_no_rowsperstrip.tiff', 'ojpeg_zackthecat_subsamp22_single_strip.tiff', 'palette-1c-1b.tiff',
    'palette-1c-4b.tiff', 'palette-1c-8b.tiff', 'quad-lzw-compat.tiff', 'quad-tile.jpg.tiff', 'rgb-3c-16b.tiff',
    'rgb-3c-8b.tiff', 'test_float64_predictor2_be_lzw.tif', 'test_float64_predictor2_le_lzw.tif', 'test_ifd_loop_subifd.tif',
    'test_ifd_loop_to_first.tif', 'test_ifd_loop_to_self.tif', 'test_two_ifds.tif', 'testfax3_bug54_1dnoEOL.tif',
    'testfax3_bug_513.tiff', 'testfax4.tiff', 'tiff_with_subifd_chain.tif', 'webp_lossless_rgba_alpha_fully_opaque.tif',
]


def tiff_lzw(data):
    """TIFF's LZW: most significant bit first, a clear code first, the code width raised one code early, a new table
    before the 4,096th entry, and the end code last."""
    out, bits, held = bytearray(), 0, 0

    def put(code, width):
        nonlocal bits, held
        bits = (bits << width) | code
        held += width
        while held >= 8:
            held -= 8
            out.append((bits >> held) & 0xFF)

    table, width, prefix = {}, 9, None
    put(256, width)
    for byte in data:
        key = (prefix, byte)
        if prefix is not None and key in table:
            prefix = table[key]
            continue
        if prefix is None:
            prefix = byte
            continue
        put(prefix, width)
        table[key] = 258 + len(table)
        if 258 + len(table) + 1 > (1 << width) and width < 12:
            width += 1
        if 258 + len(table) >= 4094:
            put(256, width)
            table, width = {}, 9
        prefix = byte
    if prefix is not None:
        put(prefix, width)
        if 258 + len(table) + 1 + 1 > (1 << width) and width < 12:
            width += 1
    put(257, width)
    if held:
        out.append((bits << (8 - held)) & 0xFF)
    return bytes(out)


def packbits(data):
    """Apple's PackBits: runs of two or more equal bytes as a repeat, the rest as literals of up to 128 bytes."""
    out, i = bytearray(), 0
    while i < len(data):
        run = 1
        while i + run < len(data) and run < 128 and data[i + run] == data[i]:
            run += 1
        if run > 1:
            out += bytes([257 - run, data[i]])
            i += run
            continue
        start = i
        while i < len(data) and i - start < 128 and (i + 1 >= len(data) or data[i + 1] != data[i]):
            i += 1
        if i == start:
            i += 1
        out.append(i - start - 1)
        out += data[start:i]
    return bytes(out)


def write_tiff(path, pixels, photometric, *, compression=1, predictor=1, planar=1, tile=None, rows_per_strip=None, order='<',
               big=False, extra_samples=None, sample_format=1, bits=None, jpeg=None):
    """A TIFF from a height x width x samples array, with every layout choice in the caller's hands: strips or tiles,
    chunky or planar, either byte order, classic or BigTIFF. Partial edge tiles are padded with zeros."""
    import struct
    import zlib
    height, width, samples = pixels.shape
    bits = bits or pixels.dtype.itemsize * 8
    if bits == 1:
        packed = np.packbits(pixels[:, :, 0].astype(bool), axis=1)
    dtype = pixels.dtype.newbyteorder(order)

    def chunk_bytes(region):
        if bits == 1:
            raw = region.tobytes()
        else:
            region = region.astype(dtype)
            if predictor == 2:
                region = region.copy()
                region[:, 1:] = (region[:, 1:].astype(np.int64) - region[:, :-1].astype(np.int64)).astype(dtype)
            if predictor == 3:
                h, w, s = region.shape
                bytes_ = region.astype(pixels.dtype.newbyteorder('>')).view(np.uint8).reshape(h, w * s, pixels.dtype.itemsize)
                shuffled = bytes_.transpose(0, 2, 1).reshape(h, -1).astype(np.int16)
                shuffled[:, s:] -= shuffled[:, :-s].copy()
                raw = (shuffled & 0xFF).astype(np.uint8).tobytes()
            else:
                raw = region.tobytes()
        if compression == 1:
            return raw
        if compression == 5:
            return tiff_lzw(raw)
        if compression == 8:
            return zlib.compress(raw)
        if compression == 32773:
            row = len(raw) // region.shape[0]
            return b''.join(packbits(raw[r * row:(r + 1) * row]) for r in range(region.shape[0]))
        if compression == 7:
            return jpeg(region)
        raise ValueError(compression)

    planes = [pixels[:, :, s:s + 1] for s in range(samples)] if planar == 2 else [pixels]
    chunks = []
    for plane in planes:
        source = packed[:, :, None] if bits == 1 else plane
        if tile:
            tw, th = tile
            for ty in range(0, height, th):
                for tx in range(0, width, tw):
                    block = np.zeros((th, tw if bits != 1 else tw // 8, source.shape[2]), source.dtype)
                    part = source[ty:ty + th, (tx if bits != 1 else tx // 8):(tx + tw if bits != 1 else (tx + tw) // 8)]
                    block[:part.shape[0], :part.shape[1]] = part
                    chunks.append(chunk_bytes(block))
        else:
            step = rows_per_strip or height
            for y in range(0, height, step):
                chunks.append(chunk_bytes(source[y:y + step]))

    tags = {256: (4, [width]), 257: (4, [height]), 258: (3, [bits] * samples), 259: (3, [compression]),
            262: (3, [photometric]), 277: (3, [samples]), 284: (3, [planar]), 339: (3, [sample_format] * samples)}
    if predictor != 1:
        tags[317] = (3, [predictor])
    if extra_samples:
        tags[338] = (3, extra_samples)
    offset_type = 16 if big else 4
    if tile:
        tags[322], tags[323] = (4, [tile[0]]), (4, [tile[1]])
        offsets_tag, counts_tag = 324, 325
    else:
        tags[278] = (4, [rows_per_strip or height])
        offsets_tag, counts_tag = 273, 279

    header = 16 if big else 8
    data_start = header
    body = bytearray()
    positions = []
    for chunk in chunks:
        positions.append(data_start + len(body))
        body += chunk
        if len(body) % 2:
            body += b'\0'
    tags[offsets_tag] = (offset_type, positions)
    tags[counts_tag] = (offset_type, [len(c) for c in chunks])

    sizes = {3: 2, 4: 4, 16: 8}
    formats = {3: 'H', 4: 'I', 16: 'Q'}
    inline = 8 if big else 4
    ifd_at = data_start + len(body)
    entry_size = 20 if big else 12
    count_size = 8 if big else 2
    values_at = ifd_at + count_size + entry_size * len(tags) + (8 if big else 4)
    entries, values = bytearray(), bytearray()
    for tag in sorted(tags):
        kind, items = tags[tag]
        data = struct.pack(order + formats[kind] * len(items), *items)
        entries += struct.pack(order + 'HH', tag, kind) + struct.pack(order + ('Q' if big else 'I'), len(items))
        if len(data) <= inline:
            entries += data.ljust(inline, b'\0')
        else:
            entries += struct.pack(order + ('Q' if big else 'I'), values_at + len(values))
            values += data
            if len(values) % 2:
                values += b'\0'
    magic = b'II' if order == '<' else b'MM'
    if big:
        head = magic + struct.pack(order + 'HHHQ', 43, 8, 0, ifd_at)
        ifd = struct.pack(order + 'Q', len(tags)) + entries + struct.pack(order + 'Q', 0)
    else:
        head = magic + struct.pack(order + 'HI', 42, ifd_at)
        ifd = struct.pack(order + 'H', len(tags)) + entries + struct.pack(order + 'I', 0)
    path.write_bytes(head + body + ifd + values)


def tiff_files():
    """libtiff's test images, byte for byte, then files Pillow (through libtiff) and this script wrote: every
    compression, layout and sample type the native decoder reads, and some it refuses, for the managed decoder to be
    held to what the native one did with each."""
    TIFF.mkdir(parents=True, exist_ok=True)
    for old in list(TIFF.glob('*.tif')) + list(TIFF.glob('*.tiff')):
        old.unlink()
    entries = libtiff_files()
    entries.update(made_tiff_files())
    write_manifest(TIFF, entries)


def libtiff_files():
    """libtiff's test images from its 4.7.1 release, the libtiff Pillow builds on, copied byte for byte, with
    libtiff's licence beside them. The tarball is checked against its SHA-256 before anything is taken from it."""
    import hashlib
    import io
    import tarfile
    entries = {}
    with urllib.request.urlopen(LIBTIFF_RELEASE) as response:
        tarball = response.read()
    if hashlib.sha256(tarball).hexdigest() != LIBTIFF_RELEASE_SHA256:
        raise SystemExit(f'{LIBTIFF_RELEASE}: the SHA-256 is not the one recorded')
    with tarfile.open(fileobj=io.BytesIO(tarball), mode='r:gz') as archive:
        def member(path):
            return archive.extractfile(f'tiff-4.7.1/{path}').read()
        for name in LIBTIFF_FILES:
            (TIFF / name).write_bytes(member(f'test/images/{name}'))
            origin = f'libtiff 4.7.1, test/images/{name} in {LIBTIFF_RELEASE}'
            if name == 'deflate-last-strip-extra-data.tiff':
                origin += ' (libtiff took it from GDAL, autotest/alg/data/utmsmall_near.tiff)'
            entries[name] = {'origin': origin, 'licence': LIBTIFF_LICENCE,
                             'producedBy': 'scripts/visual-references.py tiff: copied byte for byte', 'date': TODAY}
        (TIFF / 'LICENSE-libtiff.md').write_bytes(member('LICENSE.md'))
        entries['LICENSE-libtiff.md'] = {
            'origin': f'libtiff 4.7.1, LICENSE.md in {LIBTIFF_RELEASE}', 'licence': LIBTIFF_LICENCE,
            'producedBy': 'scripts/visual-references.py tiff: copied byte for byte, the notice libtiff\'s licence asks copies to carry',
            'date': TODAY,
        }
    return entries


def made_tiff_files():
    """TIFF files Pillow (through libtiff) and this script's own writer made from scikit-image's photographs: every
    compression, layout and sample type the native decoder reads, and some it refuses."""
    import io
    entries = {}
    tools = f'Pillow {PIL.__version__} with libtiff {features.version("libtiff")}, NumPy {np.__version__}'
    coffee = data.coffee()[120:271, 200:403]
    chelsea = data.chelsea()[40:191, 100:303]

    def made(file, how, source, by):
        entries[file] = {
            'origin': f'scikit-image {skimage.__version__}, skimage.data.{source}' if source else 'synthetic, made by the script',
            'licence': SOURCES[source][2] if source else 'no licence needed: generated pixels',
            'producedBy': f'scripts/visual-references.py tiff, {by}: {how}', 'date': TODAY,
        }

    def pillow(file, image, how, source, **options):
        image.save(TIFF / file, 'TIFF', **options)
        settings = ', '.join(f'{key}={value!r}' for key, value in sorted(options.items()) if key != 'append_images')
        made(file, how + (f', saved with {settings}' if settings else ''), source, tools)

    rgb = Image.fromarray(coffee)
    for compression in ('raw', 'tiff_lzw', 'tiff_deflate', 'tiff_adobe_deflate', 'packbits', 'jpeg'):
        pillow(f'coffee-rgb-{compression}.tiff', rgb, 'the 203 x 151 coffee crop, RGB', 'coffee', compression=compression)
        pillow(f'coffee-grey-{compression}.tiff', rgb.convert('L'), 'the coffee crop in grey', 'coffee', compression=compression)
    rgba = np.dstack([chelsea, np.tile(np.linspace(0, 255, chelsea.shape[1]).astype(np.uint8), (chelsea.shape[0], 1))])
    pillow('chelsea-rgba-lzw.tiff', Image.fromarray(rgba), 'the 203 x 151 chelsea crop with a horizontal alpha ramp', 'chelsea',
           compression='tiff_lzw')
    pillow('chelsea-cmyk.tiff', Image.fromarray(chelsea).convert('CMYK'), 'the chelsea crop in CMYK', 'chelsea', compression='raw')
    pillow('chelsea-grey16.tiff', Image.fromarray(np.asarray(Image.fromarray(chelsea).convert('L')).astype(np.uint16) * 257),
           'the chelsea crop in 16-bit grey', 'chelsea')
    bilevel = Image.fromarray(coffee).convert('L').point(lambda v: 255 if v > 110 else 0).convert('1')
    for compression in ('raw', 'packbits', 'group4', 'tiff_lzw'):
        pillow(f'coffee-bilevel-{compression}.tiff', bilevel, 'the coffee crop thresholded at 110', 'coffee', compression=compression)
    pillow('coffee-two-pages.tiff', rgb, 'two pages: the coffee crop, then the chelsea crop', 'coffee', save_all=True,
           append_images=[Image.fromarray(chelsea)])
    pillow('coffee-rgb-bigtiff.tiff', rgb, 'the coffee crop as BigTIFF', 'coffee', big_tiff=True)
    pillow('coffee-rgb-strips.tiff', rgb, 'the coffee crop in strips of 16 rows, the last one short', 'coffee',
           tiffinfo={278: 16})

    def mine(file, pixels, how, source, photometric, **options):
        write_tiff(TIFF / file, pixels, photometric, **options)
        settings = ', '.join(f'{key}={value!r}' for key, value in sorted(options.items()) if key != 'jpeg')
        made(file, f'{how}, written by the script\'s own TIFF writer with {settings}', source, f'NumPy {np.__version__}')

    def jpeg_of(region):
        out = io.BytesIO()
        Image.fromarray(region).save(out, 'JPEG', quality=90)
        return out.getvalue()

    rgb8 = np.ascontiguousarray(coffee)
    for compression, label in ((1, 'raw'), (5, 'lzw'), (8, 'deflate'), (32773, 'packbits')):
        mine(f'coffee-tiles-{label}.tiff', rgb8, 'the coffee crop in 64 x 48 tiles, the edge ones padded', 'coffee', 2,
             compression=compression, tile=(64, 48))
    mine('coffee-tiles-jpeg.tiff', rgb8, 'the coffee crop in 64 x 48 tiles, each a JPEG Pillow wrote at quality 90', 'coffee', 2,
         compression=7, tile=(64, 48), jpeg=jpeg_of)
    mine('coffee-planar.tiff', rgb8, 'the coffee crop, one plane per channel, strips of 40 rows', 'coffee', 2, planar=2,
         rows_per_strip=40)
    # 144 rows, a whole number of tiles: past the first plane the TIFF crate does not take a bottom tile's padding off,
    # and on the last plane that runs past its buffer, a panic the native library does not survive.
    mine('coffee-planar-tiles-lzw.tiff', np.ascontiguousarray(rgb8[:144]), 'the top 144 rows of the coffee crop, one plane per '
         'channel, in 32 x 48 tiles, the right ones padded', 'coffee', 2, planar=2, tile=(32, 48), compression=5)
    mine('coffee-big-endian.tiff', rgb8, 'the coffee crop, big-endian', 'coffee', 2, order='>', rows_per_strip=50)
    mine('coffee-bigtiff-tiles.tiff', rgb8, 'the coffee crop as BigTIFF in tiles', 'coffee', 2, big=True, tile=(48, 48),
         compression=8)
    mine('coffee-predictor-lzw.tiff', rgb8, 'the coffee crop with the horizontal predictor', 'coffee', 2, predictor=2, compression=5)
    rgb16 = (rgb8.astype(np.uint16) * 257 + np.arange(rgb8.shape[1], dtype=np.uint16)[None, :, None]).astype(np.uint16)
    mine('coffee-rgb16-predictor.tiff', rgb16, 'the coffee crop in 16 bits, a ramp in the low byte, horizontal predictor', 'coffee',
         2, predictor=2, compression=8)
    mine('coffee-rgb16-big-endian.tiff', rgb16, 'the 16-bit coffee crop, big-endian', 'coffee', 2, order='>', rows_per_strip=37)
    alpha16 = np.tile(np.linspace(0, 65535, rgb8.shape[1]).astype(np.uint16), (rgb8.shape[0], 1))
    mine('coffee-rgba16.tiff', np.dstack([rgb16, alpha16]), 'the 16-bit coffee crop with an alpha ramp', 'coffee', 2,
         extra_samples=[2])
    mine('coffee-rgba-associated.tiff', np.dstack([rgb8, rgba[:, :, 3]]), 'the coffee crop with associated alpha', 'coffee', 2,
         extra_samples=[1])
    mine('coffee-rgb-two-extra.tiff', np.dstack([rgb8, rgba[:, :, 3], 255 - rgba[:, :, 3]]),
         'the coffee crop with two unspecified extra samples', 'coffee', 2, extra_samples=[0, 0])
    floats = (rgb8.astype(np.float32) / 255.0 * 1.25 - 0.1).astype(np.float32)
    floats[0, :3, 0] = [np.nan, np.inf, -np.inf]
    mine('coffee-float.tiff', floats, 'the coffee crop as floats from -0.1 to 1.15, with a NaN and two infinities', 'coffee', 2,
         sample_format=3)
    mine('coffee-float-predictor.tiff', floats, 'the float coffee crop with the floating-point predictor', 'coffee', 2,
         sample_format=3, predictor=3, compression=8)
    mine('coffee-float-rgba.tiff', np.dstack([floats, floats[:, :, :1]]), 'the float coffee crop with its red as alpha', 'coffee', 2,
         sample_format=3, extra_samples=[2])
    grey16 = rgb16[:, :, :1]
    mine('coffee-grey16-white-is-zero.tiff', grey16, 'the 16-bit red of the coffee crop, white is zero', 'coffee', 0)
    mine('coffee-grey8-white-is-zero.tiff', rgb8[:, :, 1:2], 'the green of the coffee crop, white is zero', 'coffee', 0,
         compression=32773)
    mine('coffee-cmyk16.tiff', np.dstack([rgb16, rgb16[:, :, :1]]), 'the 16-bit coffee crop with its red as the black channel',
         'coffee', 5)
    bits = (np.asarray(bilevel) > 0).astype(np.uint8)[:, :, None]
    mine('coffee-bilevel-tiles.tiff', bits, 'the thresholded coffee crop, one bit per pixel, in 32 x 32 tiles', 'coffee', 1,
         bits=1, tile=(32, 32))
    mine('coffee-bilevel-strips.tiff', bits, 'the thresholded coffee crop, one bit per pixel, white is zero, strips of 10',
         'coffee', 0, bits=1, rows_per_strip=10, compression=8)
    mine('coffee-grey-int8.tiff', rgb8[:, :, :1].astype(np.int8), 'the red of the coffee crop as signed samples', 'coffee', 1,
         sample_format=2)
    mine('coffee-grey4.tiff', (rgb8[:, :, :1] >> 4).astype(np.uint8), 'the red of the coffee crop as 4-bit samples, unpacked',
         'coffee', 1, bits=4)
    return entries


def ccitt_files():
    """Fax streams libtiff coded, through Pillow, for the core's CCITT decoder: Group 4, and Group 3 one and two
    dimensional, with and without fill before each end of line. Each `.fax` is a TIFF strip's bytes; the `.bits` beside
    it is the image a line at a time, a bit a pixel, most significant first, 1 for black, from the pixels Pillow coded
    (its photometric interpretation turned back into fax colours)."""
    import io
    CCITT.mkdir(parents=True, exist_ok=True)
    for old in list(CCITT.glob('*.fax')) + list(CCITT.glob('*.bits')):
        old.unlink()
    entries = {}
    tools = f'Pillow {PIL.__version__} with libtiff {features.version("libtiff")}, NumPy {np.__version__}'
    coffee = Image.fromarray(data.coffee()[120:271, 200:403]).convert('L').point(lambda v: 255 if v > 110 else 0).convert('1')
    yy, xx = np.mgrid[0:61, 0:1800]
    stripes = Image.fromarray(((xx // (1 + yy % 9) + yy) % 5 < 2)).convert('1')
    images = {'coffee': (coffee, 'the 203 x 151 coffee crop thresholded at 110', 'coffee'),
              'stripes': (stripes, '1800 x 61 stripes of changing widths, runs past the 1728 make-up code', None)}
    variants = {'g4': ('group4', None, 'Group 4'), 'g3-1d': ('group3', 0, 'Group 3 one-dimensional'),
                'g3-2d': ('group3', 1, 'Group 3 two-dimensional'), 'g3-1d-fill': ('group3', 4, 'Group 3 one-dimensional, fill before EOL'),
                'g3-2d-fill': ('group3', 5, 'Group 3 two-dimensional, fill before EOL')}
    for name, (image, how, source) in images.items():
        for variant, (compression, options, label) in variants.items():
            out = io.BytesIO()
            image.save(out, 'TIFF', compression=compression, **({'tiffinfo': {292: options}} if options is not None else {}))
            out.seek(0)
            with Image.open(out) as back:
                offsets, counts = back.tag_v2[273], back.tag_v2[279]
                if len(offsets) != 1:
                    raise SystemExit(f'{name} {variant}: {len(offsets)} strips')
                black = (np.asarray(back) != 0) if back.tag_v2[262] == 1 else (np.asarray(back) == 0)
            file = f'{name}-{variant}-{image.width}x{image.height}'
            (CCITT / f'{file}.fax').write_bytes(out.getvalue()[offsets[0]:offsets[0] + counts[0]])
            (CCITT / f'{file}.bits').write_bytes(np.packbits(black, axis=1).tobytes())
            for suffix in ('fax', 'bits'):
                entries[f'{file}.{suffix}'] = {
                    'origin': f'scikit-image {skimage.__version__}, skimage.data.{source}' if source else 'synthetic, made by the script',
                    'licence': SOURCES[source][2] if source else 'no licence needed: generated pixels',
                    'producedBy': f'scripts/visual-references.py ccitt, {tools}: {how}, '
                                  + (f'coded {label} by libtiff, the strip\'s bytes' if suffix == 'fax' else 'the pixels coded, 1 for black'),
                    'date': TODAY,
                }
    write_manifest(CCITT, entries)


# The ICC profiles of Clinton Ingram's Compact ICC Profiles (CC0-1.0), at one commit, each checked against its SHA-256.
# Matrix/TRC profiles of the kinds the colour engine reads first: a pure gamma as 'curv' (v2) and as 'para' (v4), the
# sRGB parametric curve (Display P3), ProPhoto, Rec. 2020, and a tabulated 'curv' with few points (sRGB-v2-micro).
ICC_REPOSITORY = 'https://github.com/saucecontrol/Compact-ICC-Profiles'
ICC_COMMIT = 'bdd84663061bc4ae95ca70decff54f581e27f702'
ICC_LICENCE = 'CC0-1.0, as the repository states: "Creative Commons Zero v1.0 Universal" (LICENSE in the repository)'
ICC_PROFILES = {
    'AdobeCompat-v2.icc': '60fb2adecacf82132db0b1c09b303316f3bbd9e2823e7ba096d01627d12d57c9',
    'AdobeCompat-v4.icc': '1e35b53d118eba6835a7bac06137ea87cd5ad6eee97b20a88b29ab6356b00e43',
    'DisplayP3-v4.icc': 'cb51de38e482ee974c0c76b9689e16aad04bad16e226fed2f30c842d15ff3a3d',
    'ProPhoto-v4.icc': '090daf740c136b4a63bf979d64f034b4a65aa5abbb04a0917729222afe2bb5c2',
    'Rec2020-v4.icc': '135ebd418b668c0ca56a8dea6d262c4deccae8166e0ca8264b7d7f35863ccb4b',
    'sRGB-v2-micro.icc': '0a8a33aea66a6f154a5642ebe168ef287e73265d9f7b51c42a45e6eedbacda7a',
}
# The profiles that also get a JPEG, for the APP2 path.
ICC_JPEG = ['AdobeCompat-v4.icc', 'DisplayP3-v4.icc']
ICC_PATCH = 8


def icc_chart():
    """A chart of 256 colours, one 8 x 8 patch each, on a 16 x 16 grid of patches: the 6 x 6 x 6 cube of 0, 51, ...,
    255 per channel, then 40 greys. 8 x 8 keeps every patch on JPEG blocks of its own."""
    levels = [0, 51, 102, 153, 204, 255]
    colours = [(r, g, b) for r in levels for g in levels for b in levels]
    colours += [(v, v, v) for v in np.linspace(0, 255, 40).round().astype(int)]
    pixels = np.zeros((16 * ICC_PATCH, 16 * ICC_PATCH, 3), dtype=np.uint8)
    for i, colour in enumerate(colours):
        y, x = divmod(i, 16)
        pixels[y * ICC_PATCH:(y + 1) * ICC_PATCH, x * ICC_PATCH:(x + 1) * ICC_PATCH] = colour
    return Image.fromarray(pixels, 'RGB')


def icc_files():
    """The chart tagged with each profile, as PNG (iCCP) and, for two of them, as JPEG at quality 100, 4:4:4 (APP2);
    and what LittleCMS makes of each, through Pillow's ImageCms: the pixels converted to its built-in sRGB with the
    relative colorimetric intent. For a JPEG, LittleCMS converts the pixels Pillow decoded."""
    import hashlib
    import io
    from PIL import ImageCms
    ICC.mkdir(parents=True, exist_ok=True)
    lcms = f'LittleCMS {ImageCms.core.littlecms_version} through Pillow {PIL.__version__}'
    srgb = ImageCms.createProfile('sRGB')
    intent = ImageCms.Intent.RELATIVE_COLORIMETRIC
    entries = {}
    chart = icc_chart()
    chart.save(ICC / 'chart.png')
    entries['chart.png'] = {
        'origin': 'made here: 256 colours, one 8 x 8 patch each (the 6 x 6 x 6 cube of 0, 51, ..., 255, then 40 greys)',
        'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py icc, NumPy {np.__version__} and Pillow {PIL.__version__}',
        'date': TODAY,
    }
    for name, sha256 in ICC_PROFILES.items():
        url = f'https://raw.githubusercontent.com/saucecontrol/Compact-ICC-Profiles/{ICC_COMMIT}/profiles/{name}'
        with urllib.request.urlopen(url) as response:
            profile = response.read()
        if hashlib.sha256(profile).hexdigest() != sha256:
            raise SystemExit(f'{url}: the SHA-256 is not the one recorded')
        (ICC / name).write_bytes(profile)
        entries[name] = {
            'origin': f'{ICC_REPOSITORY}, profiles/{name} at commit {ICC_COMMIT}', 'licence': ICC_LICENCE,
            'producedBy': f'scripts/visual-references.py icc: copied byte for byte, SHA-256 {sha256}', 'date': TODAY,
        }

        stem = Path(name).stem
        source = ImageCms.ImageCmsProfile(io.BytesIO(profile))
        chart.save(ICC / f'chart-{stem}.png', icc_profile=profile)
        entries[f'chart-{stem}.png'] = {
            'origin': f'chart.png tagged with {name}', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, Pillow {PIL.__version__}: the pixels of chart.png, the profile in iCCP',
            'date': TODAY,
        }
        ImageCms.profileToProfile(chart, source, srgb, renderingIntent=intent, outputMode='RGB').save(ICC / f'chart-{stem}-srgb.png')
        entries[f'chart-{stem}-srgb.png'] = {
            'origin': f'chart-{stem}.png converted to sRGB', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, {lcms}: {name} to LittleCMS\'s built-in sRGB, relative colorimetric',
            'date': TODAY,
        }

        if name in ICC_JPEG:
            chart.save(ICC / f'chart-{stem}.jpg', quality=100, subsampling=0, icc_profile=profile)
            entries[f'chart-{stem}.jpg'] = {
                'origin': f'chart.png tagged with {name}', 'licence': 'made for these tests',
                'producedBy': f'scripts/visual-references.py icc, Pillow {PIL.__version__} (libjpeg {features.version("jpg")}): '
                              'quality 100, 4:4:4, the profile in APP2',
                'date': TODAY,
            }
            decoded = Image.open(ICC / f'chart-{stem}.jpg').convert('RGB')
            ImageCms.profileToProfile(decoded, source, srgb, renderingIntent=intent, outputMode='RGB').save(ICC / f'chart-{stem}-jpeg-srgb.png')
            entries[f'chart-{stem}-jpeg-srgb.png'] = {
                'origin': f'chart-{stem}.jpg as Pillow decodes it, converted to sRGB', 'licence': 'made for these tests',
                'producedBy': f'scripts/visual-references.py icc, {lcms}: {name} to LittleCMS\'s built-in sRGB, relative colorimetric',
                'date': TODAY,
            }
    icc_grey_files(entries, lcms, srgb, intent)
    icc_lut_files(entries, lcms, srgb, intent, chart)
    icc_intent_files(entries, lcms, srgb, chart)
    icc_cmyk_files(entries, lcms, srgb)
    write_manifest(ICC, entries)


# The rendering intents. Two LUT profiles with a different table for each intent, each with a black above zero so that
# black-point compensation has something to move; a scanner profile whose media white is D65, the case where the
# absolute intent differs from the relative one. The matrix profiles above are converted with every intent too.
ICC_PROPHOTO_COLORANTS = np.array([[0.7977, 0.1352, 0.0313], [0.2880, 0.7119, 0.0001], [0.0000, 0.0000, 0.8249]])
ICC_D65 = np.array([0.9505, 1.0, 1.0891])
def icc_intent_tables():
    """Each intent's table: colorants, gamma, and the black as a share of D50 (XYZ = colorants x linear x (1 - k) + D50 x k)."""
    return {
        b'A2B0': (ICC_LUT_COLORANTS, 2.2, 0.01),
        b'A2B1': (ICC_LUT_COLORANTS, 2.2, 0.004),
        b'A2B2': (ICC_PROPHOTO_COLORANTS, 1.8, 0.0),
    }


ICC_INTENTS = {'perceptual': 0, 'relative': 1, 'saturation': 2, 'absolute': 3}


def icc_profile(version, device_class, pcs, tags, white=None, space=b'RGB '):
    """A profile of the given class, data colour space and connection space, with a 'wtpt' of `white` (D50 if none) and
    the given tags."""
    import struct
    white = ICC_D50 if white is None else white

    def s15(v):
        return struct.pack('>i', round(v * 65536))

    tags = [(b'wtpt', b'XYZ ' + b'\0' * 4 + b''.join(s15(v) for v in white))] + tags
    offset = 128 + 4 + 12 * len(tags)
    table, body = b'', b''
    for signature, data in tags:
        while (offset + len(body)) % 4:
            body += b'\0'
        table += signature + struct.pack('>II', offset + len(body), len(data))
        body += data
    major = bytes([4, 0x30, 0, 0]) if version == 4 else bytes([2, 0x10, 0, 0])
    header = (struct.pack('>I', offset + len(body)) + b'\0' * 4 + major + device_class + space + pcs + b'\0' * 12
              + b'acsp' + b'\0' * 24 + struct.pack('>I', 0) + b''.join(s15(v) for v in ICC_D50) + b'\0' * 48)
    assert len(header) == 128
    return header + struct.pack('>I', len(tags)) + table + body


def icc_table_xyz(colorants, gamma, black):
    """The XYZ (D50) at the CLUT's nodes for a table of these colorants and black; the gamma is the input curves'."""
    return icc_lut_grid() @ colorants.T * (1 - black) + ICC_D50 * black


def icc_mft2_xyz_table(colorants, gamma, black):
    import struct
    xyz = icc_table_xyz(colorants, gamma, black)
    data = b'mft2' + b'\0' * 4 + bytes([3, 3, ICC_LUT_GRID, 0])
    data += b''.join(struct.pack('>i', 65536 if i % 4 == 0 else 0) for i in range(9))
    data += struct.pack('>HH', 256, 2)
    data += np.round((np.linspace(0, 1, 256) ** gamma) * 65535).astype('>u2').tobytes() * 3
    data += np.clip(np.round(xyz * 32768), 0, 65535).astype('>u2').tobytes()
    data += struct.pack('>HH', 0, 65535) * 3
    return data


def icc_mab_lab_table(colorants, gamma, black):
    import struct
    lab = icc_lut_lab(icc_table_xyz(colorants, gamma, black))
    para = b'para' + b'\0' * 4 + struct.pack('>H', 0) + b'\0' * 2 + struct.pack('>i', round(gamma * 65536))
    identity = b'curv' + b'\0' * 4 + struct.pack('>I', 0)
    header = 32
    b_curves = identity * 3
    clut_at = header + len(b_curves)
    encoded = np.stack([lab[:, 0] / 100, (lab[:, 1] + 128) / 255, (lab[:, 2] + 128) / 255], axis=1)
    clut = bytes([ICC_LUT_GRID] * 3 + [0] * 13) + bytes([2, 0, 0, 0])
    clut += np.clip(np.round(encoded * 65535), 0, 65535).astype('>u2').tobytes()
    while len(clut) % 4:
        clut += b'\0'
    data = b'mAB ' + b'\0' * 4 + bytes([3, 3, 0, 0]) + struct.pack('>IIIII', header, 0, 0, clut_at, clut_at + len(clut))
    return data + b_curves + clut + para * 3


def icc_scanner_profile():
    """A version 2 input (scanner) profile, matrix/TRC: Adobe RGB colorants (D50), a 'curv' gamma of 2.2, and a media
    white of D65, which the absolute intent scales by and the relative one does not."""
    import struct

    def xyz(values):
        return b'XYZ ' + b'\0' * 4 + b''.join(struct.pack('>i', round(v * 65536)) for v in values)

    curve = b'curv' + b'\0' * 4 + struct.pack('>IH', 1, round(2.2 * 256)) + b'\0' * 2
    colorants = ICC_LUT_COLORANTS.T
    tags = [(b'rXYZ', xyz(colorants[0])), (b'gXYZ', xyz(colorants[1])), (b'bXYZ', xyz(colorants[2])),
            (b'rTRC', curve), (b'gTRC', curve), (b'bTRC', curve)]
    return icc_profile(2, b'scnr', b'XYZ ', tags, white=ICC_D65)


def icc_intent_files(entries, lcms, srgb, chart):
    """Each intent profile, and two of the matrix profiles above, converted with each intent, and with the relative one
    and black-point compensation."""
    import io
    from PIL import ImageCms
    made = {
        'Intents-mft2-XYZ-v2.icc': icc_profile(2, b'mntr', b'XYZ ', [(t, icc_mft2_xyz_table(*v)) for t, v in icc_intent_tables().items()]),
        'Intents-mAB-Lab-v4.icc': icc_profile(4, b'mntr', b'Lab ', [(t, icc_mab_lab_table(*v)) for t, v in icc_intent_tables().items()]),
        'Scanner-v2.icc': icc_scanner_profile(),
    }
    for name, profile in made.items():
        (ICC / name).write_bytes(profile)
        entries[name] = {
            'origin': 'made here: ' + ('a scanner profile, Adobe RGB colorants (D50), gamma 2.2, media white D65' if name.startswith('Scanner')
                                       else f'an A2B0, A2B1 and A2B2 of different colorants, gammas and blacks, a {ICC_LUT_GRID}-point grid'),
            'licence': 'made for these tests',
            'producedBy': 'scripts/visual-references.py icc: icc_profile, the bytes written by hand to ICC.1', 'date': TODAY,
        }
        stem = Path(name).stem
        chart.save(ICC / f'chart-{stem}.png', icc_profile=profile)
        entries[f'chart-{stem}.png'] = {
            'origin': f'chart.png tagged with {name}', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, Pillow {PIL.__version__}: the pixels of chart.png, the profile in iCCP',
            'date': TODAY,
        }

    for stem in ['Intents-mft2-XYZ-v2', 'Intents-mAB-Lab-v4', 'Scanner-v2', 'DisplayP3-v4', 'AdobeCompat-v2']:
        source = ImageCms.ImageCmsProfile(io.BytesIO((ICC / f'{stem}.icc').read_bytes()))
        # The LUT profiles' references are LittleCMS's resampling, as the engine's (see above); a matrix profile's are
        # LittleCMS's default, its matrix/TRC optimisation.
        lut = ImageCms.Flags.FORCE_CLUT if stem.startswith('Intents') else ImageCms.Flags.NONE
        variants = [(n, i, lut) for n, i in ICC_INTENTS.items()]
        variants.append(('relative-bpc', 1, lut | ImageCms.Flags.BLACKPOINTCOMPENSATION))
        for variant, intent, flags in variants:
            out = f'intent-{stem}-{variant}.png'
            ImageCms.profileToProfile(chart, source, srgb, renderingIntent=ImageCms.Intent(intent), outputMode='RGB', flags=flags).save(ICC / out)
            entries[out] = {
                'origin': f'chart-{stem}.png converted to sRGB', 'licence': 'made for these tests',
                'producedBy': f'scripts/visual-references.py icc, {lcms}: {stem}.icc to LittleCMS\'s built-in sRGB, '
                              f'intent {variant.replace("-bpc", "")}'
                              + (', black-point compensation' if flags & ImageCms.Flags.BLACKPOINTCOMPENSATION else '')
                              + (', FORCE_CLUT' if lut else ''),
                'date': TODAY,
            }


# LUT-based profiles, written here: Adobe RGB's colorants (D50) and a gamma of 2.2, sampled into each of the three
# A2B tag types the engine reads. The transform is a known one; what the tests check is the reading of the tables
# (curves, CLUT order, interpolation, the connection space's encoding), with LittleCMS reading the same bytes.
# Each row sums to D50's X, Y and Z, so that the grey axis is grey: RGB 1, 1, 1 is the white point.
ICC_LUT_COLORANTS = np.array([[0.6097, 0.2053, 0.1492], [0.3111, 0.6257, 0.0632], [0.0195, 0.0609, 0.7445]])
ICC_LUT_GAMMA = 2.2
ICC_LUT_GRID = 17
ICC_D50 = np.array([0.9642, 1.0, 0.8249])


def icc_lut_xyz(rgb):
    """XYZ (D50) of linear RGB in 0..1, rows of three."""
    return rgb @ ICC_LUT_COLORANTS.T


def icc_lut_lab(xyz):
    t = xyz / ICC_D50
    f = np.where(t > (6 / 29) ** 3, np.cbrt(t), t / (3 * (6 / 29) ** 2) + 4 / 29)
    return np.stack([116 * f[:, 1] - 16, 500 * (f[:, 0] - f[:, 1]), 200 * (f[:, 1] - f[:, 2])], axis=1)


def icc_lut_grid():
    """The CLUT's nodes, linear RGB, the first channel varying slowest as ICC orders them."""
    levels = np.linspace(0, 1, ICC_LUT_GRID)
    return np.array([(r, g, b) for r in levels for g in levels for b in levels])


def icc_lut_profile(version, tag, a2b0):
    """A monitor profile of the RGB colour space: a 'wtpt' of D50 and an 'A2B0' of the given bytes."""
    import struct

    def s15(v):
        return struct.pack('>i', round(v * 65536))

    pcs = b'Lab ' if tag == 'lab' else b'XYZ '
    d50 = b''.join(s15(v) for v in ICC_D50)
    tags = [(b'wtpt', b'XYZ ' + b'\0' * 4 + d50), (b'A2B0', a2b0)]
    offset = 128 + 4 + 12 * len(tags)
    table, body = b'', b''
    for signature, data in tags:
        while (offset + len(body)) % 4:
            body += b'\0'
        table += signature + struct.pack('>II', offset + len(body), len(data))
        body += data
    size = offset + len(body)
    major = bytes([4, 0x30, 0, 0]) if version == 4 else bytes([2, 0x10, 0, 0])
    header = (struct.pack('>I', size) + b'\0' * 4 + major + b'mntrRGB ' + pcs + b'\0' * 12 + b'acsp'
              + b'\0' * 24 + struct.pack('>I', 0) + d50 + b'\0' * 48)
    assert len(header) == 128
    return header + struct.pack('>I', len(tags)) + table + body


def icc_lut_mft2_xyz():
    """lut16Type: identity matrix, 256-entry input curves of the gamma, the CLUT of XYZ in u1Fixed15 (1.0 at 0x8000),
    two-entry identity output curves."""
    import struct
    xyz = icc_lut_xyz(icc_lut_grid())
    entries = 256
    data = b'mft2' + b'\0' * 4 + bytes([3, 3, ICC_LUT_GRID, 0])
    data += b''.join(struct.pack('>i', 65536 if i % 4 == 0 else 0) for i in range(9))
    data += struct.pack('>HH', entries, 2)
    curve = np.round((np.linspace(0, 1, entries) ** ICC_LUT_GAMMA) * 65535).astype('>u2').tobytes()
    data += curve * 3
    data += np.clip(np.round(xyz * 32768), 0, 65535).astype('>u2').tobytes()
    data += struct.pack('>HH', 0, 65535) * 3
    return data


def icc_lut_mft1_lab():
    """lut8Type: identity matrix, 256-entry input curves of the gamma, the CLUT of Lab in 8 bits (L * 255 / 100,
    a and b + 128), identity output curves."""
    import struct
    lab = icc_lut_lab(icc_lut_xyz(icc_lut_grid()))
    data = b'mft1' + b'\0' * 4 + bytes([3, 3, ICC_LUT_GRID, 0])
    data += b''.join(struct.pack('>i', 65536 if i % 4 == 0 else 0) for i in range(9))
    curve = np.round((np.linspace(0, 1, 256) ** ICC_LUT_GAMMA) * 255).astype(np.uint8).tobytes()
    data += curve * 3
    encoded = np.stack([lab[:, 0] * 255 / 100, lab[:, 1] + 128, lab[:, 2] + 128], axis=1)
    data += np.clip(np.round(encoded), 0, 255).astype(np.uint8).tobytes()
    data += np.arange(256, dtype=np.uint8).tobytes() * 3
    return data


def icc_lut_mab_lab():
    """lutAtoBType: A curves a 'para' gamma, a 16-bit CLUT of Lab in the version 4 encoding (L * 65535 / 100,
    (a + 128) * 65535 / 255), B curves the identity; no M curves, no matrix."""
    import struct
    lab = icc_lut_lab(icc_lut_xyz(icc_lut_grid()))
    para = b'para' + b'\0' * 4 + struct.pack('>H', 0) + b'\0' * 2 + struct.pack('>i', round(ICC_LUT_GAMMA * 65536))
    identity = b'curv' + b'\0' * 4 + struct.pack('>I', 0)
    header = 32
    b_curves = identity * 3
    clut_at = header + len(b_curves)
    encoded = np.stack([lab[:, 0] / 100, (lab[:, 1] + 128) / 255, (lab[:, 2] + 128) / 255], axis=1)
    clut = bytes([ICC_LUT_GRID] * 3 + [0] * 13) + bytes([2, 0, 0, 0])
    clut += np.clip(np.round(encoded * 65535), 0, 65535).astype('>u2').tobytes()
    while len(clut) % 4:
        clut += b'\0'
    a_at = clut_at + len(clut)
    data = b'mAB ' + b'\0' * 4 + bytes([3, 3, 0, 0]) + struct.pack('>IIIII', header, 0, 0, clut_at, a_at)
    assert len(data) == header
    return data + b_curves + clut + para * 3


def icc_lut_files(entries, lcms, srgb, intent, chart):
    """The chart tagged with each LUT profile, as PNG, and what LittleCMS makes of each in sRGB."""
    import io
    from PIL import ImageCms
    profiles = {
        'Lut-mft2-XYZ-v2.icc': icc_lut_profile(2, 'xyz', icc_lut_mft2_xyz()),
        'Lut-mft1-Lab-v2.icc': icc_lut_profile(2, 'lab', icc_lut_mft1_lab()),
        'Lut-mAB-Lab-v4.icc': icc_lut_profile(4, 'lab', icc_lut_mab_lab()),
    }
    for name, profile in profiles.items():
        (ICC / name).write_bytes(profile)
        entries[name] = {
            'origin': f'made here: Adobe RGB colorants (D50) and a gamma of {ICC_LUT_GAMMA} sampled into an A2B0 '
                      f'({name.split("-")[1]}, {name.split("-")[2]} connection space, a {ICC_LUT_GRID}-point grid)',
            'licence': 'made for these tests',
            'producedBy': 'scripts/visual-references.py icc: icc_lut_profile, the bytes written by hand to ICC.1', 'date': TODAY,
        }
        stem = Path(name).stem
        source = ImageCms.ImageCmsProfile(io.BytesIO(profile))
        chart.save(ICC / f'chart-{stem}.png', icc_profile=profile)
        entries[f'chart-{stem}.png'] = {
            'origin': f'chart.png tagged with {name}', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, Pillow {PIL.__version__}: the pixels of chart.png, the profile in iCCP',
            'date': TODAY,
        }
        ImageCms.profileToProfile(chart, source, srgb, renderingIntent=intent, outputMode='RGB',
                                  flags=ImageCms.Flags.FORCE_CLUT).save(ICC / f'chart-{stem}-srgb.png')
        entries[f'chart-{stem}-srgb.png'] = {
            'origin': f'chart-{stem}.png converted to sRGB', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, {lcms}: {name} to LittleCMS\'s built-in sRGB, relative colorimetric, '
                          'FORCE_CLUT',
            'date': TODAY,
        }


# CMYK printer profiles, written here. A press is modelled, not measured: each ink's coverage is its amount through a dot
# gain (coverage = amount ^ 0.8, in the A or input curves), and the paper's reflectance in linear RGB is filtered by each
# ink with some crosstalk between them, then taken to XYZ (D50) through the RGB LUT profiles' colorants, so that paper is
# D50. The transform is a known one; what the tests check is the reading of four-input tables, with LittleCMS reading the
# same bytes. CMYK values are ink amounts, 0 for none, as ICC defines them.
ICC_CMYK_GRID = 9
ICC_CMYK_GAIN = 0.8
ICC_CMYK_LEVELS = [0, 85, 170, 255]
# How much of red, green and blue light each of C, M, Y and K takes at full coverage.
ICC_CMYK_ABSORPTION = np.array([[0.95, 0.25, 0.10], [0.10, 0.92, 0.15], [0.02, 0.08, 0.94], [0.92, 0.92, 0.92]])


def icc_cmyk_chart():
    """256 CMYK colours, one 8 x 8 patch each, on a 16 x 16 grid: every combination of 0, 85, 170 and 255 in each ink."""
    levels = ICC_CMYK_LEVELS
    colours = [(c, m, y, k) for c in levels for m in levels for y in levels for k in levels]
    pixels = np.zeros((16 * ICC_PATCH, 16 * ICC_PATCH, 4), dtype=np.uint8)
    for i, colour in enumerate(colours):
        y, x = divmod(i, 16)
        pixels[y * ICC_PATCH:(y + 1) * ICC_PATCH, x * ICC_PATCH:(x + 1) * ICC_PATCH] = colour
    return Image.fromarray(pixels, 'CMYK')


def icc_cmyk_lab():
    """Lab (D50) at the CLUT's nodes, coverage of C, M, Y and K, the first ink varying slowest as ICC orders them."""
    levels = np.linspace(0, 1, ICC_CMYK_GRID)
    coverage = np.array([(c, m, y, k) for c in levels for m in levels for y in levels for k in levels])
    rgb = np.ones((len(coverage), 3))
    for ink in range(4):
        rgb *= 1 - coverage[:, ink:ink + 1] * ICC_CMYK_ABSORPTION[ink]
    return icc_lut_lab(icc_lut_xyz(rgb))


def icc_cmyk_mft2_lab():
    """lut16Type of four inputs: identity matrix, 256-entry input curves of the dot gain, the CLUT of Lab in version 2's
    16-bit encoding (L 100 at 0xFF00, a and b + 128 times 256), two-entry identity output curves."""
    import struct
    lab = icc_cmyk_lab()
    data = b'mft2' + b'\0' * 4 + bytes([4, 3, ICC_CMYK_GRID, 0])
    data += b''.join(struct.pack('>i', 65536 if i % 4 == 0 else 0) for i in range(9))
    data += struct.pack('>HH', 256, 2)
    data += np.round((np.linspace(0, 1, 256) ** ICC_CMYK_GAIN) * 65535).astype('>u2').tobytes() * 4
    encoded = np.stack([lab[:, 0] * 65280 / 100, (lab[:, 1] + 128) * 256, (lab[:, 2] + 128) * 256], axis=1)
    data += np.clip(np.round(encoded), 0, 65535).astype('>u2').tobytes()
    data += struct.pack('>HH', 0, 65535) * 3
    return data


def icc_cmyk_mab_lab():
    """lutAtoBType of four inputs: A curves a 'para' of the dot gain, a 16-bit CLUT of Lab in the version 4 encoding, B
    curves the identity; no M curves, no matrix."""
    import struct
    lab = icc_cmyk_lab()
    para = b'para' + b'\0' * 4 + struct.pack('>H', 0) + b'\0' * 2 + struct.pack('>i', round(ICC_CMYK_GAIN * 65536))
    identity = b'curv' + b'\0' * 4 + struct.pack('>I', 0)
    header = 32
    b_curves = identity * 3
    clut_at = header + len(b_curves)
    encoded = np.stack([lab[:, 0] / 100, (lab[:, 1] + 128) / 255, (lab[:, 2] + 128) / 255], axis=1)
    clut = bytes([ICC_CMYK_GRID] * 4 + [0] * 12) + bytes([2, 0, 0, 0])
    clut += np.clip(np.round(encoded * 65535), 0, 65535).astype('>u2').tobytes()
    while len(clut) % 4:
        clut += b'\0'
    data = b'mAB ' + b'\0' * 4 + bytes([4, 3, 0, 0]) + struct.pack('>IIIII', header, 0, 0, clut_at, clut_at + len(clut))
    assert len(data) == header
    return data + b_curves + clut + para * 4


# The printer's separation, Lab to ink amounts, for a B2A0 (#1095): a rough inverse of the model above, not an exact one,
# since LittleCMS only reads it. Grey component replacement takes K as 1 - max(R, G, B) of the colour's linear RGB, C, M and Y
# what remains, coverage back to amount through the dot gain, and the total of the four amounts is kept to the ink limit by
# lowering C, M and Y. So Lab 0 separates to all the black and a third of 160% each of C, M and Y, not to all four inks: the
# black point LittleCMS finds with black-point compensation is that ink-limited black, lighter than the device's.
ICC_B2A_GRID = 17
ICC_B2A_INK_LIMIT = 2.6


def icc_lab_xyz(lab):
    fy = (lab[:, 0] + 16) / 116
    f = np.stack([fy + lab[:, 1] / 500, fy, fy - lab[:, 2] / 200], axis=1)
    return ICC_D50 * np.where(f > 6 / 29, f ** 3, 3 * (6 / 29) ** 2 * (f - 4 / 29))


def icc_cmyk_separation(lab):
    """Ink amounts, rows of C, M, Y and K, 0 to 1, of Lab (D50) rows."""
    rgb = np.clip(icc_lut_xyz_inverse(icc_lab_xyz(lab)), 0, 1)
    k = 1 - rgb.max(axis=1, keepdims=True)
    cmy = np.where(k < 1, (1 - rgb - k) / np.where(k < 1, 1 - k, 1), 1)
    amounts = np.concatenate([cmy, k], axis=1) ** (1 / ICC_CMYK_GAIN)
    over = amounts.sum(axis=1, keepdims=True) - ICC_B2A_INK_LIMIT
    cmy_total = amounts[:, :3].sum(axis=1, keepdims=True)
    scale = np.where(over > 0, (cmy_total - over) / np.where(cmy_total > 0, cmy_total, 1), 1)
    amounts[:, :3] *= scale
    return amounts


def icc_lut_xyz_inverse(xyz):
    """Linear RGB of XYZ (D50) rows, the inverse of icc_lut_xyz."""
    return xyz @ np.linalg.inv(ICC_LUT_COLORANTS).T


def icc_b2a_lab_grid(legacy16):
    """Lab at the B2A CLUT's nodes, L, a and b, L varying slowest: the table's input encoding read back, version 2's 16-bit
    Lab for a lut16Type of a Lab connection space, version 4's otherwise."""
    levels = np.linspace(0, 1, ICC_B2A_GRID)
    nodes = np.array([(l, a, b) for l in levels for a in levels for b in levels])
    if legacy16:
        return np.stack([nodes[:, 0] * 65535 / 65280 * 100, nodes[:, 1] * 65535 / 256 - 128, nodes[:, 2] * 65535 / 256 - 128], axis=1)
    return np.stack([nodes[:, 0] * 100, nodes[:, 1] * 255 - 128, nodes[:, 2] * 255 - 128], axis=1)


def icc_cmyk_b2a_mft2():
    """lut16Type of three inputs and four outputs: identity matrix, two-entry identity input curves, the separation of the
    CLUT's nodes as coverage, then 256-entry output curves taking coverage to amount through the dot gain."""
    import struct
    coverage = icc_cmyk_separation(icc_b2a_lab_grid(legacy16=True)) ** ICC_CMYK_GAIN
    data = b'mft2' + b'\0' * 4 + bytes([3, 4, ICC_B2A_GRID, 0])
    data += b''.join(struct.pack('>i', 65536 if i % 4 == 0 else 0) for i in range(9))
    data += struct.pack('>HH', 2, 256)
    data += struct.pack('>HH', 0, 65535) * 3
    data += np.clip(np.round(coverage * 65535), 0, 65535).astype('>u2').tobytes()
    data += np.round((np.linspace(0, 1, 256) ** (1 / ICC_CMYK_GAIN)) * 65535).astype('>u2').tobytes() * 4
    return data


def icc_cmyk_b2a_mft1():
    """lut8Type of three inputs and four outputs: identity matrix and input curves, the separation as amounts, 8-bit,
    identity output curves; the Lab of its input is version 4's, as for every lut8Type."""
    import struct
    amounts = icc_cmyk_separation(icc_b2a_lab_grid(legacy16=False))
    identity = np.arange(256, dtype=np.uint8).tobytes()
    data = b'mft1' + b'\0' * 4 + bytes([3, 4, ICC_B2A_GRID, 0])
    data += b''.join(struct.pack('>i', 65536 if i % 4 == 0 else 0) for i in range(9))
    data += identity * 3
    data += np.clip(np.round(amounts * 255), 0, 255).astype(np.uint8).tobytes()
    data += identity * 4
    return data


def icc_cmyk_mba_lab():
    """lutBtoAType of three inputs and four outputs, every stage there: identity B curves, an identity matrix with no
    offsets, identity M curves, a 16-bit CLUT of the separation as coverage, and A curves a 'para' taking coverage to amount
    through the dot gain."""
    import struct
    coverage = icc_cmyk_separation(icc_b2a_lab_grid(legacy16=False)) ** ICC_CMYK_GAIN
    identity = b'curv' + b'\0' * 4 + struct.pack('>I', 0)
    para = b'para' + b'\0' * 4 + struct.pack('>H', 0) + b'\0' * 2 + struct.pack('>i', round(65536 / ICC_CMYK_GAIN))
    matrix = b''.join(struct.pack('>i', 65536 if i in (0, 4, 8) else 0) for i in range(12))
    header = 32
    b_at = header
    matrix_at = b_at + len(identity) * 3
    m_at = matrix_at + len(matrix)
    clut_at = m_at + len(identity) * 3
    clut = bytes([ICC_B2A_GRID] * 3 + [0] * 13) + bytes([2, 0, 0, 0])
    clut += np.clip(np.round(coverage * 65535), 0, 65535).astype('>u2').tobytes()
    while len(clut) % 4:
        clut += b'\0'
    data = b'mBA ' + b'\0' * 4 + bytes([3, 4, 0, 0]) + struct.pack('>IIIII', b_at, matrix_at, m_at, clut_at, clut_at + len(clut))
    assert len(data) == header
    return data + identity * 3 + matrix + identity * 3 + clut + para * 4


def icc_with_profile(jpeg, profile):
    """A JPEG's bytes with `profile` in APP2 segments right after its SOI, as ICC.1 Annex B.4 splits a profile."""
    import struct
    chunk = 65519
    parts = [profile[i:i + chunk] for i in range(0, len(profile), chunk)]
    segments = b''.join(b'\xff\xe2' + struct.pack('>H', 2 + 14 + len(part)) + b'ICC_PROFILE\0' + bytes([i + 1, len(parts)]) + part
                        for i, part in enumerate(parts))
    return jpeg[:2] + segments + jpeg[2:]


def icc_cmyk_files(entries, lcms, srgb):
    """The CMYK chart as a JPEG tagged with each CMYK profile, the YCCK photograph of the JPEG references tagged with one,
    and what LittleCMS makes of each in sRGB with each intent, from the inks Pillow decoded. LittleCMS's default resampling
    of a four-channel transform is the one FORCE_CLUT forces, a 17-point grid."""
    import io
    from PIL import ImageCms
    chart = icc_cmyk_chart()
    # The version 2 profile has a relative table too, the same: with black-point compensation LittleCMS then finds no black only
    # because a printer's CMYK profile takes its black from a B2A0, which neither has, not because the intent has no table.
    mft2 = icc_cmyk_mft2_lab()
    # With a B2A0, LittleCMS takes the black point of the relative intent with black-point compensation from a perceptual
    # round trip, Lab 0 through the B2A0 and back (#1095): one profile for each type a B2A can be.
    b2a = {
        'mft2': (icc_cmyk_b2a_mft2(), 'a lut16Type B2A0, version 2\'s 16-bit Lab in'),
        'mft1': (icc_cmyk_b2a_mft1(), 'a lut8Type B2A0'),
        'mBA': (icc_cmyk_mba_lab(), 'a lutBtoAType B2A0 with every stage'),
    }
    profiles = {
        'Cmyk-mft2-Lab-v2.icc': icc_profile(2, b'prtr', b'Lab ', [(b'A2B0', mft2), (b'A2B1', mft2)], space=b'CMYK'),
        'Cmyk-mAB-Lab-v4.icc': icc_profile(4, b'prtr', b'Lab ', [(b'A2B0', icc_cmyk_mab_lab())], space=b'CMYK'),
        'Cmyk-mft2-Lab-v2-B2A-mft2.icc': icc_profile(2, b'prtr', b'Lab ', [(b'A2B0', mft2), (b'A2B1', mft2), (b'B2A0', b2a['mft2'][0])],
                                                     space=b'CMYK'),
        'Cmyk-mft2-Lab-v2-B2A-mft1.icc': icc_profile(2, b'prtr', b'Lab ', [(b'A2B0', mft2), (b'A2B1', mft2), (b'B2A0', b2a['mft1'][0])],
                                                     space=b'CMYK'),
        'Cmyk-mAB-Lab-v4-B2A-mBA.icc': icc_profile(4, b'prtr', b'Lab ', [(b'A2B0', icc_cmyk_mab_lab()), (b'B2A0', b2a['mBA'][0])],
                                                   space=b'CMYK'),
    }
    for name, profile in profiles.items():
        (ICC / name).write_bytes(profile)
        separation = (f', and {b2a[name.split("-")[-1][:-4]][1]} the separation of Lab on a {ICC_B2A_GRID}-point grid with grey '
                      f'component replacement and a total ink limit of {ICC_B2A_INK_LIMIT:.0%}') if '-B2A-' in name else ', no B2A tag'
        entries[name] = {
            'origin': f'made here: a printer modelled by a dot gain of {ICC_CMYK_GAIN} and four inks filtering the paper, sampled into '
                      f'{"an A2B0 and the same A2B1" if "mft2" in name.split("-")[1] else "an A2B0"} ({name.split("-")[1]}, '
                      f'{name.split("-")[2]} connection space, a {ICC_CMYK_GRID}-point grid on each ink){separation}',
            'licence': 'made for these tests',
            'producedBy': 'scripts/visual-references.py icc: icc_profile, the bytes written by hand to ICC.1', 'date': TODAY,
        }
        stem = Path(name).stem
        source = ImageCms.ImageCmsProfile(io.BytesIO(profile))
        chart.save(ICC / f'chart-{stem}.jpg', quality=100, subsampling=0, icc_profile=profile)
        entries[f'chart-{stem}.jpg'] = {
            'origin': f'made here: 256 CMYK colours, one 8 x 8 patch each (every combination of {", ".join(map(str, ICC_CMYK_LEVELS))} '
                      f'in each ink), tagged with {name}',
            'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, Pillow {PIL.__version__} (libjpeg {features.version("jpg")}): quality 100, '
                          'the inks stored inverted under an Adobe marker as Pillow writes CMYK, the profile in APP2',
            'date': TODAY,
        }
        decoded = Image.open(ICC / f'chart-{stem}.jpg')
        decoded.load()
        for variant, intent, flags in [('relative', 1, ImageCms.Flags.NONE), ('perceptual', 0, ImageCms.Flags.NONE),
                                       ('relative-bpc', 1, ImageCms.Flags.BLACKPOINTCOMPENSATION)]:
            out = f'chart-{stem}-jpeg-srgb.png' if variant == 'relative' else f'intent-{stem}-{variant}.png'
            ImageCms.profileToProfile(decoded, source, srgb, renderingIntent=ImageCms.Intent(intent), outputMode='RGB',
                                      flags=flags | ImageCms.Flags.FORCE_CLUT).save(ICC / out)
            entries[out] = {
                'origin': f'chart-{stem}.jpg as Pillow decodes it, converted to sRGB', 'licence': 'made for these tests',
                'producedBy': f'scripts/visual-references.py icc, {lcms}: {name} to LittleCMS\'s built-in sRGB, '
                              f'intent {variant.replace("-bpc", "")}'
                              + (', black-point compensation' if flags & ImageCms.Flags.BLACKPOINTCOMPENSATION else '')
                              + ', FORCE_CLUT',
                'date': TODAY,
            }

    name = 'Cmyk-mft2-Lab-v2.icc'
    tagged = icc_with_profile((JPEG / 'chelsea-ycck.jpg').read_bytes(), profiles[name])
    (ICC / 'chelsea-ycck-Cmyk-mft2-Lab-v2.jpg').write_bytes(tagged)
    entries['chelsea-ycck-Cmyk-mft2-Lab-v2.jpg'] = {
        'origin': f'chelsea-ycck.jpg of the JPEG references, tagged with {name}', 'licence': read_manifest(JPEG)['chelsea-ycck.jpg']['licence'],
        'producedBy': 'scripts/visual-references.py icc, icc_with_profile: the file\'s bytes with the profile in an APP2 segment after SOI',
        'date': TODAY,
    }
    decoded = Image.open(io.BytesIO(tagged))
    decoded.load()
    ImageCms.profileToProfile(decoded, ImageCms.ImageCmsProfile(io.BytesIO(profiles[name])), srgb, renderingIntent=ImageCms.Intent(1),
                              outputMode='RGB', flags=ImageCms.Flags.FORCE_CLUT).save(ICC / 'chelsea-ycck-Cmyk-mft2-Lab-v2-srgb.png')
    entries['chelsea-ycck-Cmyk-mft2-Lab-v2-srgb.png'] = {
        'origin': 'chelsea-ycck-Cmyk-mft2-Lab-v2.jpg as Pillow decodes it, converted to sRGB', 'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py icc, {lcms}: {name} to LittleCMS\'s built-in sRGB, intent relative, FORCE_CLUT',
        'date': TODAY,
    }


# A LUT profile's references are LittleCMS's 33-point resampling of the transform (Flags.FORCE_CLUT), which the engine
# reproduces. Without it, LittleCMS picks the resampling or, for some tables, OptimizeByComputingLinearization, whose
# results differ from the resampling's by a level here and there and are no closer to the profile (#984).


# Grey profiles. The repository's sGrey has sRGB's curve, so it checks that a grey profile is read and changes next to
# nothing; the gamma 1.8 one, written here, is the conversion that moves the levels.
ICC_GREY_PROFILES = {
    'sGrey-v4.icc': '00c0f94e09127520a17dc0e1d9264b5702081d96dbdb1549ee88e3631ce42a9d',
}
ICC_GREY_GAMMA = 1.8


def icc_grey_profile(gamma):
    """A version 2 monitor profile of the GRAY colour space with the XYZ connection space: a 'wtpt' of D50 and a
    'kTRC' of one u8Fixed8 gamma. The least a grey profile is, as ICC.1 describes it."""
    import struct

    def s15(v):
        return struct.pack('>i', round(v * 65536))

    d50 = s15(0.9642) + s15(1.0) + s15(0.8249)
    wtpt = b'XYZ ' + b'\0' * 4 + d50
    ktrc = b'curv' + b'\0' * 4 + struct.pack('>IH', 1, round(gamma * 256)) + b'\0' * 2
    tags = [(b'wtpt', wtpt), (b'kTRC', ktrc)]
    offset = 128 + 4 + 12 * len(tags)
    table, body = b'', b''
    for signature, data in tags:
        table += signature + struct.pack('>II', offset + len(body), len(data))
        body += data
    size = offset + len(body)
    header = (struct.pack('>I', size) + b'\0' * 4 + bytes([2, 0x10, 0, 0]) + b'mntrGRAYXYZ ' + b'\0' * 12 + b'acsp'
              + b'\0' * 24 + struct.pack('>I', 0) + d50 + b'\0' * 48)
    assert len(header) == 128
    return header + struct.pack('>I', len(tags)) + table + body


def icc_grey_ramp():
    """Every grey level 0 to 255, one 8 x 8 patch each, on a 16 x 16 grid of patches."""
    pixels = np.zeros((16 * ICC_PATCH, 16 * ICC_PATCH), dtype=np.uint8)
    for v in range(256):
        y, x = divmod(v, 16)
        pixels[y * ICC_PATCH:(y + 1) * ICC_PATCH, x * ICC_PATCH:(x + 1) * ICC_PATCH] = v
    return Image.fromarray(pixels, 'L')


def icc_grey_files(entries, lcms, srgb, intent):
    """The grey ramp tagged with each grey profile, as an 8-bit grey PNG and a one-component JPEG at quality 100, and
    what LittleCMS makes of each in sRGB."""
    import hashlib
    import io
    from PIL import ImageCms
    ramp = icc_grey_ramp()
    ramp.save(ICC / 'grey-ramp.png')
    entries['grey-ramp.png'] = {
        'origin': 'made here: the 256 grey levels, one 8 x 8 patch each', 'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py icc, NumPy {np.__version__} and Pillow {PIL.__version__}', 'date': TODAY,
    }
    profiles = {}
    for name, sha256 in ICC_GREY_PROFILES.items():
        url = f'https://raw.githubusercontent.com/saucecontrol/Compact-ICC-Profiles/{ICC_COMMIT}/profiles/{name}'
        with urllib.request.urlopen(url) as response:
            profile = response.read()
        if hashlib.sha256(profile).hexdigest() != sha256:
            raise SystemExit(f'{url}: the SHA-256 is not the one recorded')
        profiles[name] = profile
        entries[name] = {
            'origin': f'{ICC_REPOSITORY}, profiles/{name} at commit {ICC_COMMIT}', 'licence': ICC_LICENCE,
            'producedBy': f'scripts/visual-references.py icc: copied byte for byte, SHA-256 {sha256}', 'date': TODAY,
        }
    made = f'Grey-g{round(ICC_GREY_GAMMA * 10)}.icc'
    profiles[made] = icc_grey_profile(ICC_GREY_GAMMA)
    entries[made] = {
        'origin': f'made here: a version 2 grey profile, D50 white point, kTRC a gamma of {ICC_GREY_GAMMA}',
        'licence': 'made for these tests',
        'producedBy': 'scripts/visual-references.py icc: icc_grey_profile, the bytes written by hand to ICC.1', 'date': TODAY,
    }

    for name, profile in profiles.items():
        (ICC / name).write_bytes(profile)
        stem = Path(name).stem
        source = ImageCms.ImageCmsProfile(io.BytesIO(profile))
        ramp.save(ICC / f'grey-{stem}.png', icc_profile=profile)
        entries[f'grey-{stem}.png'] = {
            'origin': f'grey-ramp.png tagged with {name}', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, Pillow {PIL.__version__}: 8-bit grey, the profile in iCCP',
            'date': TODAY,
        }
        ImageCms.profileToProfile(ramp, source, srgb, renderingIntent=intent, outputMode='RGB').save(ICC / f'grey-{stem}-srgb.png')
        entries[f'grey-{stem}-srgb.png'] = {
            'origin': f'grey-{stem}.png converted to sRGB', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, {lcms}: {name} to LittleCMS\'s built-in sRGB, relative colorimetric',
            'date': TODAY,
        }
        ramp.save(ICC / f'grey-{stem}.jpg', quality=100, icc_profile=profile)
        entries[f'grey-{stem}.jpg'] = {
            'origin': f'grey-ramp.png tagged with {name}', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, Pillow {PIL.__version__} (libjpeg {features.version("jpg")}): '
                          'one component, quality 100, the profile in APP2',
            'date': TODAY,
        }
        decoded = Image.open(ICC / f'grey-{stem}.jpg').convert('L')
        ImageCms.profileToProfile(decoded, source, srgb, renderingIntent=intent, outputMode='RGB').save(ICC / f'grey-{stem}-jpeg-srgb.png')
        entries[f'grey-{stem}-jpeg-srgb.png'] = {
            'origin': f'grey-{stem}.jpg as Pillow decodes it, converted to sRGB', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py icc, {lcms}: {name} to LittleCMS\'s built-in sRGB, relative colorimetric',
            'date': TODAY,
        }


# The point adjustments, each on a photograph, by name: what the file is called, the photograph, and how. Values on a
# 0..1 scale (8-bit over 255), computed in float64, rounded half up; alpha, where there is any, kept.
POINT_OPERATIONS = {
    'gamma-2.2': ('astronaut.png', 'gamma', {'gamma': 2.2}),
    'gamma-0.5': ('coffee.png', 'gamma', {'gamma': 0.5}),
    'levels-30-220-1.3-10-240': ('astronaut.png', 'levels', {'low': 30, 'high': 220, 'gamma': 1.3, 'out_low': 10, 'out_high': 240}),
    'levels-0-128': ('coffee.png', 'levels', {'low': 0, 'high': 128, 'gamma': 1.0, 'out_low': 0, 'out_high': 255}),
    'curves-s': ('astronaut.png', 'curves', {'points': [(0, 0), (64, 40), (128, 128), (192, 215), (255, 255)]}),
    'curves-inverse': ('coffee.png', 'curves', {'points': [(0, 255), (255, 0)]}),
    'curves-peak': ('chelsea.png', 'curves', {'points': [(20, 0), (128, 200), (230, 100)]}),
    'threshold-128': ('astronaut.png', 'threshold', {'level': 128}),
    'threshold-90': ('coffee.png', 'threshold', {'level': 90}),
}


def point_operations():
    """Each point adjustment applied to a photograph by NumPy, or SciPy's PchipInterpolator for a curve: the reference the
    managed adjustments are held to. The functions are written here from their definitions, not from the module's code."""
    from scipy.interpolate import PchipInterpolator
    import scipy
    OPERATIONS.mkdir(parents=True, exist_ok=True)
    entries = {}
    for name, (photo, kind, arguments) in POINT_OPERATIONS.items():
        rgba = np.asarray(Image.open(PHOTOGRAPHS / photo).convert('RGBA'))
        rgb = rgba[..., :3].astype(np.float64) / 255.0
        if kind == 'gamma':
            result = np.power(rgb, 1.0 / arguments['gamma'])
            how = f'v ** (1 / {arguments["gamma"]})'
        elif kind == 'levels':
            low, span = arguments['low'] / 255.0, (arguments['high'] - arguments['low']) / 255.0
            out_low, out_span = arguments['out_low'] / 255.0, (arguments['out_high'] - arguments['out_low']) / 255.0
            result = out_low + np.power(np.clip((rgb - low) / span, 0.0, 1.0), 1.0 / arguments['gamma']) * out_span
            how = f'levels {arguments}'
        elif kind == 'curves':
            points = np.array(arguments['points'], dtype=np.float64) / 255.0
            curve = PchipInterpolator(points[:, 0], points[:, 1])
            result = curve(np.clip(rgb, points[0, 0], points[-1, 0]))
            how = f'SciPy {scipy.__version__} PchipInterpolator through {arguments["points"]}, clamped to the first and last input'
        else:
            r, g, b = (rgba[..., c].astype(np.int64) for c in range(3))
            luma = (2126 * r + 7152 * g + 722 * b + 5000) // 10000
            white = (luma >= arguments['level'])[..., None]
            result = np.where(white, 1.0, 0.0) * np.ones_like(rgb)
            how = f'Rec. 709 luma (2126 R + 7152 G + 722 B + 5000) // 10000 >= {arguments["level"]}'
        out = rgba.copy()
        out[..., :3] = np.clip(np.floor(result * 255.0 + 0.5), 0, 255).astype(np.uint8)
        Image.fromarray(out, 'RGBA').save(OPERATIONS / f'{name}.png', optimize=False)
        entries[f'{name}.png'] = {
            'origin': f'Photographs/{photo}, {kind}',
            'licence': f'that of Photographs/{photo}, as References/Photographs/references.json states it',
            'producedBy': f'scripts/visual-references.py operations, {TOOLS}: {how}, rounded half up', 'date': TODAY,
        }
    entries.update(geometry_operations())
    entries.update(filter_operations())
    write_manifest(OPERATIONS, entries)


def filter_operations():
    """The unsharp mask, a convolution, the median and Sobel's edges, by SciPy's ndimage and scikit-image (edges repeated,
    mode="nearest"): the references ImageFilters and the sharpen are held to. Each is written here from its definition."""
    from scipy import ndimage
    from skimage import filters
    import scipy
    import skimage
    entries = {}
    rng = np.random.default_rng(986)

    def photo(name):
        return np.asarray(Image.open(PHOTOGRAPHS / name).convert('RGB')).astype(np.float64)

    def save(name, pixels, origin, how, mode='RGB'):
        Image.fromarray(np.clip(np.floor(pixels + 0.5), 0, 255).astype(np.uint8), mode).save(OPERATIONS / f'{name}.png')
        entries[f'{name}.png'] = {
            'origin': origin, 'licence': f'that of {origin.split(",")[0]}, as References/Photographs/references.json states it',
            'producedBy': f'scripts/visual-references.py operations, {TOOLS}: {how}', 'date': TODAY,
        }

    def per_channel(image, function):
        return np.stack([function(image[..., c]) for c in range(image.shape[2])], axis=-1)

    # The unsharp mask on the image crate's Gaussian: its kernel from sigma (an odd size of at least 3, weights normalised),
    # edges repeated, horizontal then vertical, rounded half away from zero; then v + amount (v - blur) where |v - blur| > threshold.
    sigma, amount, threshold = 1.5, 1.5, 2
    size = int(max(((sigma - 0.8) / 0.3 + 1) * 2 + 1, 3))
    size += 1 - size % 2
    weights = np.exp(-0.5 * ((np.arange(size) - size // 2) / sigma) ** 2)
    weights /= weights.sum()
    image = photo('chelsea.png')
    blurred = per_channel(image, lambda c: ndimage.correlate1d(ndimage.correlate1d(c, weights, axis=1, mode='nearest'),
                                                               weights, axis=0, mode='nearest'))
    blurred = np.floor(blurred + 0.5)
    difference = image - blurred
    sharpened = np.where(np.abs(difference) > threshold, np.clip(image + amount * difference, 0, 255), image)
    save('unsharp-1.5-1.5-2', sharpened, 'Photographs/chelsea.png, sharpened',
         f'SciPy {scipy.__version__} ndimage.correlate1d with the image crate\'s Gaussian kernel (sigma {sigma}, {size} taps), '
         f'mode="nearest", rounded half up; then v + {amount} (v - blur) where |v - blur| > {threshold}, clamped, rounded half up')

    # A convolution kernel five wide and three high, not symmetric either way, so a kernel read transposed or flipped fails;
    # weights apply to the pixel they sit over (correlation), plus a bias of half the scale.
    kernel = np.array([[1, 0, 0, 0, -1], [2, 0, 0, 0, -2], [1, 0, 1, 0, -1]], dtype=np.float64) / 4
    image = photo('coffee.png')
    convolved = per_channel(image, lambda c: ndimage.correlate(c, kernel, mode='nearest')) + 0.5 * 255
    save('convolve-5x3', convolved, 'Photographs/coffee.png, convolved',
         f'SciPy {scipy.__version__} ndimage.correlate(kernel {kernel.tolist()}, mode="nearest") + 127.5 per colour channel, clamped, rounded half up')

    # The median of a 5 x 5 window on a photograph with salt-and-pepper noise in 5% of its pixels.
    image = photo('astronaut.png')
    noisy = image.copy()
    hit = rng.random(noisy.shape[:2]) < 0.05
    noisy[hit] = np.where(rng.random(hit.sum()) < 0.5, 0, 255)[:, None]
    Image.fromarray(noisy.astype(np.uint8), 'RGB').save(OPERATIONS / 'median-source.png')
    entries['median-source.png'] = {
        'origin': 'Photographs/astronaut.png with 5% of its pixels set to black or white (NumPy, seed 986)',
        'licence': 'that of Photographs/astronaut.png, as References/Photographs/references.json states it',
        'producedBy': f'scripts/visual-references.py operations, {TOOLS}', 'date': TODAY,
    }
    save('median-5', per_channel(noisy, lambda c: ndimage.median_filter(c, size=5, mode='nearest')),
         'Photographs/astronaut.png, noisy, median', f'SciPy {scipy.__version__} ndimage.median_filter(size=5, mode="nearest") per channel')

    # Sobel's gradient magnitude on a grey photograph, in scikit-image's scale: sqrt((h^2 + v^2) / 2), each kernel over 4.
    grey = np.asarray(Image.open(PHOTOGRAPHS / 'rocket.png').convert('L'))
    Image.fromarray(grey, 'L').save(OPERATIONS / 'sobel-source.png')
    entries['sobel-source.png'] = {
        'origin': 'Photographs/rocket.png in grey', 'licence': 'that of Photographs/rocket.png, as References/Photographs/references.json states it',
        'producedBy': f'scripts/visual-references.py operations, Pillow {PIL.__version__}: convert("L")', 'date': TODAY,
    }
    edges = filters.sobel(grey.astype(np.float64) / 255, mode='nearest') * 255
    save('sobel', edges, 'Photographs/rocket.png, grey, edges',
         f'scikit-image {skimage.__version__} filters.sobel(mode="nearest") on values over 255, times 255, rounded half up', mode='L')
    return entries


def geometry_operations():
    """Rotation, affine and perspective transforms by scikit-image's warp (bilinear, order=1, a constant background,
    pixel centres at integer coordinates), and padding and trimming by Pillow: the references ImageGeometry is held to."""
    from PIL import ImageChops, ImageOps
    from skimage import transform
    entries = {}

    def photo(name):
        return np.asarray(Image.open(PHOTOGRAPHS / name).convert('RGB'))

    def save(name, pixels, origin, how):
        Image.fromarray(np.clip(np.floor(pixels + 0.5), 0, 255).astype(np.uint8), 'RGB').save(OPERATIONS / f'{name}.png')
        entries[f'{name}.png'] = {
            'origin': origin, 'licence': f'that of {origin.split(",")[0]}, as References/Photographs/references.json states it',
            'producedBy': f'scripts/visual-references.py operations, {TOOLS}: {how}', 'date': TODAY,
        }

    # A clockwise angle is scikit-image's counter-clockwise one negated.
    for name, source, degrees, resize, background in [('rotate-30-expand', 'astronaut.png', 30, True, 255),
                                                      ('rotate-17.5-crop', 'coffee.png', 17.5, False, 0)]:
        rotated = transform.rotate(photo(source), -degrees, resize=resize, order=1, mode='constant', cval=background,
                                   preserve_range=True)
        save(name, rotated, f'Photographs/{source}, rotated',
             f'skimage.transform.rotate(-{degrees}, resize={resize}, order=1, mode="constant", cval={background}, preserve_range=True), rounded half up')

    image = photo('chelsea.png')
    forward = np.array([[0.8, 0.2, 10.0], [-0.1, 0.9, 20.0], [0, 0, 1]])
    affine = transform.warp(image, transform.AffineTransform(matrix=forward).inverse, output_shape=(300, 400), order=1,
                            mode='constant', cval=128, preserve_range=True)
    save('affine', affine, 'Photographs/chelsea.png, affine',
         f'skimage.transform.warp(AffineTransform(matrix={forward[:2].tolist()}).inverse, output_shape=(300, 400), order=1, cval=128, preserve_range=True), rounded half up')

    image = photo('rocket.png')
    h, w = image.shape[0] - 1, image.shape[1] - 1
    source = np.array([[0, 0], [w, 0], [w, h], [0, h]], dtype=np.float64)
    target = np.array([[30, 10], [w - 20, 40], [w - 50, h - 10], [10, h - 30]], dtype=np.float64)
    projective = transform.ProjectiveTransform.from_estimate(source, target)
    perspective = transform.warp(image, projective.inverse, output_shape=image.shape[:2], order=1, mode='constant', cval=0,
                                 preserve_range=True)
    save('perspective', perspective, 'Photographs/rocket.png, perspective',
         f'skimage.transform.ProjectiveTransform.from_estimate(image corners, {target.tolist()}), warp(inverse, order=1, cval=0, preserve_range=True), rounded half up')

    # Padding, and the trim that takes it off again: exactly, and within a tolerance of noise in the border.
    crop = Image.fromarray(photo('astronaut.png')[100:260, 150:330])
    crop.save(OPERATIONS / 'pad-source.png')
    entries['pad-source.png'] = {
        'origin': 'Photographs/astronaut.png, rows 100-259, columns 150-329',
        'licence': 'that of Photographs/astronaut.png, as References/Photographs/references.json states it',
        'producedBy': f'scripts/visual-references.py operations, {TOOLS}: a crop', 'date': TODAY,
    }
    padded = ImageOps.expand(crop, border=(12, 7, 20, 3), fill=(255, 0, 255))
    padded.save(OPERATIONS / 'pad.png')
    entries['pad.png'] = {
        'origin': 'pad-source.png, padded', 'licence': 'that of Photographs/astronaut.png',
        'producedBy': f'scripts/visual-references.py operations, Pillow {PIL.__version__}: ImageOps.expand(border=(12, 7, 20, 3), fill=(255, 0, 255))',
        'date': TODAY,
    }
    rng = np.random.default_rng(986)
    noisy = np.asarray(padded).astype(np.int32)
    inside = np.zeros(noisy.shape[:2], dtype=bool)
    inside[7:7 + crop.height, 12:12 + crop.width] = True
    noise = rng.integers(-3, 4, size=noisy.shape)
    noisy[~inside] = np.clip(noisy[~inside] + noise[~inside], 0, 255)
    noisy[0, 0] = (255, 0, 255)
    noisy_image = Image.fromarray(noisy.astype(np.uint8), 'RGB')
    noisy_image.save(OPERATIONS / 'pad-noisy.png')
    entries['pad-noisy.png'] = {
        'origin': 'pad.png with its border jittered by up to 3 steps (NumPy, seed 986), its top-left pixel kept',
        'licence': 'that of Photographs/astronaut.png',
        'producedBy': f'scripts/visual-references.py operations, {TOOLS}', 'date': TODAY,
    }
    for name, source_image, tolerance in [('trim', padded, 0), ('trim-noisy-3', noisy_image, 3)]:
        background = Image.new('RGB', source_image.size, source_image.getpixel((0, 0)))
        difference = ImageChops.difference(source_image, background).point(lambda v: 255 if v > tolerance else 0)
        box = difference.getbbox(alpha_only=False)
        source_image.crop(box).save(OPERATIONS / f'{name}.png')
        entries[f'{name}.png'] = {
            'origin': f'{"pad.png" if tolerance == 0 else "pad-noisy.png"}, trimmed', 'licence': 'that of Photographs/astronaut.png',
            'producedBy': f'scripts/visual-references.py operations, Pillow {PIL.__version__}: the bounding box of ImageChops.difference '
                          f'from the top-left pixel\'s colour, above {tolerance} on any channel; crop',
            'date': TODAY,
        }
    return entries


# ExifTool, the oracle for EXIF, and its own test images, the fixtures: real files from cameras and phones, a few KB
# each. One tagged release from the official GitHub mirror, checked against its SHA-256; run with any Perl 5.
EXIFTOOL_VERSION = '13.64'
EXIFTOOL_SHA256 = '6ed24bfbe1ce38d0e7800f8e4132f9bfce2a29f4256d924d0458f59fd64b513a'
EXIFTOOL_LICENCE = ('the same terms as Perl itself, the Perl Artistic License or GPL, as ExifTool\'s README states: '
                    '"Copyright 2003-2026, Phil Harvey. This is free software; you can redistribute it and/or modify it '
                    'under the same terms as Perl itself (either the Perl Artistic License or GPL)."')
# t/images files: cameras of ten makers, three phones, a GPS block, and a TIFF.
EXIF_FIXTURES = ['Apple.jpg', 'Canon.jpg', 'FujiFilm.jpg', 'Google.jpg', 'GoPro.jpg', 'GPS.jpg', 'Kodak.jpg', 'Motorola.jpg',
                 'Nikon.jpg', 'Olympus.jpg', 'Panasonic.jpg', 'Pentax.jpg', 'Sony.jpg', 'ExifTool.tif']


EXIFTOOL_URL = f'https://github.com/exiftool/exiftool/archive/refs/tags/{EXIFTOOL_VERSION}.tar.gz'


def exiftool_json(output):
    """ExifTool's -j output with a tag it lists more than once (-a), as two warnings, kept as "Group:Tag (2)" and so on:
    json.loads alone keeps the last and drops the rest."""
    def pairs(items):
        record = {}
        for key, value in items:
            name, count = key, 1
            while name in record:
                count += 1
                name = f'{key} ({count})'
            record[name] = value
        return record
    return json.loads(output, object_pairs_hook=pairs)


def exiftool(work):
    """ExifTool's release, checked against its SHA-256 and unpacked into work: (perl, the release's directory)."""
    import hashlib
    import io
    import tarfile
    perl = shutil.which('perl')
    if perl is None:
        raise SystemExit('ExifTool needs Perl 5 on the PATH (Git for Windows ships one).')
    with urllib.request.urlopen(EXIFTOOL_URL) as response:
        tarball = response.read()
    if hashlib.sha256(tarball).hexdigest() != EXIFTOOL_SHA256:
        raise SystemExit(f'{EXIFTOOL_URL}: the SHA-256 is not the one recorded')
    with tarfile.open(fileobj=io.BytesIO(tarball), mode='r:gz') as archive:
        archive.extractall(work, filter='data')
    return perl, Path(work) / f'exiftool-{EXIFTOOL_VERSION}'


def exif_files():
    """The fixtures, the GPS block also carried by a PNG (eXIf) and a WebP (EXIF chunk), and what ExifTool reads from each:
    every EXIF tag with its IFD and ID, numbers without print conversion (-n), unknown tags too (-u), duplicates (-a), and
    the signed GPS position."""
    import subprocess
    import tempfile
    url = EXIFTOOL_URL
    EXIF.mkdir(parents=True, exist_ok=True)
    # exif-written, webp-written and tiff-written keep their own entries in the same manifest.
    entries = {name: entry for name, entry in read_manifest(EXIF).items()
               if name in ('exiftool-written.json', 'webp-written.json', 'tiff-written.json')}
    with tempfile.TemporaryDirectory() as work:
        perl, tool = exiftool(work)
        for name in EXIF_FIXTURES:
            shutil.copyfile(tool / 't' / 'images' / name, EXIF / name)
            entries[name] = {
                'origin': f'ExifTool {EXIFTOOL_VERSION}, t/images/{name}, from {url}', 'licence': EXIFTOOL_LICENCE,
                'producedBy': f'scripts/visual-references.py exif: copied byte for byte, the tarball checked against SHA-256 {EXIFTOOL_SHA256}',
                'date': TODAY,
            }

        gps = Image.open(EXIF / 'GPS.jpg')
        exif = gps.info['exif']
        gps.save(EXIF / 'GPS.png', exif=exif)
        gps.save(EXIF / 'GPS.webp', exif=exif, lossless=True)
        gps.save(EXIF / 'GPS.avif', exif=exif)
        for name, how in [('GPS.png', 'an eXIf chunk'), ('GPS.webp', 'an EXIF chunk, lossless'),
                          ('GPS.avif', f'an Exif item, written by libavif {features.version("avif")}')]:
            entries[name] = {
                'origin': f'GPS.jpg\'s pixels and EXIF block in {how}', 'licence': EXIFTOOL_LICENCE,
                'producedBy': f'scripts/visual-references.py exif, Pillow {PIL.__version__}', 'date': TODAY,
            }

        names = EXIF_FIXTURES + ['GPS.png', 'GPS.webp', 'GPS.avif']
        output = subprocess.run(
            [perl, str(tool / 'exiftool'), '-j', '-n', '-G1', '-D', '-u', '-a', '-EXIF:all',
             '-Composite:GPSLatitude', '-Composite:GPSLongitude', '-Composite:GPSAltitude'] + [str(EXIF / n) for n in names],
            capture_output=True, check=True).stdout
        tags = exiftool_json(output)
        for record in tags:
            record['SourceFile'] = Path(record['SourceFile']).name
        (EXIF / 'exiftool.json').write_text(json.dumps(tags, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
        entries['exiftool.json'] = {
            'origin': 'what ExifTool reads from each file here', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py exif, ExifTool {EXIFTOOL_VERSION} on Perl: '
                          '-j -n -G1 -D -u -a -EXIF:all and the composite GPS latitude, longitude and altitude',
            'date': TODAY,
        }
    write_manifest(EXIF, entries)


# ExifTool's test images and packets carrying XMP: a packet in a JPEG, one extended across APP1 segments, in a PNG
# iTXt and a WebP chunk, a phone's, and the RDF forms its sidecar files exercise.
XMP_FIXTURES = ['XMP.jpg', 'ExtendedXMP.jpg', 'ExifTool.jpg', 'Google.jpg', 'MWG.jpg', 'PhotoMechanic.jpg', 'PNG.png',
                'RIFF.webp', 'PLUS.xmp', 'XMP.xmp', 'XMP2.xmp', 'XMP3.xmp', 'XMP4.xmp', 'XMP5.xmp', 'XMP6.xmp', 'XMP7.xmp',
                'XMP8.xmp', 'XMP9.xmp']
# A position wherever a file can carry one, written by ExifTool into two of them: the EXIF GPS directory, exif:GPS in XMP,
# and the IPTC Extension's location structure, whose GPS fields sit one level down.
XMP_GPS = {'XmpGps.jpg': 'XMP.jpg', 'XmpGps.png': 'PNG.png'}
XMP_GPS_TAGS = ['-EXIF:GPSLatitude=45.4642', '-EXIF:GPSLatitudeRef=N', '-EXIF:GPSLongitude=9.19', '-EXIF:GPSLongitudeRef=E',
                '-XMP-exif:GPSLatitude=45.4642', '-XMP-exif:GPSLongitude=9.19', '-XMP-exif:GPSAltitude=122',
                '-XMP-iptcExt:LocationCreatedCity=Milano', '-XMP-iptcExt:LocationCreatedGPSLatitude=45.4642',
                '-XMP-iptcExt:LocationCreatedGPSLongitude=9.19']


def xmp_files():
    """The XMP fixtures, and what ExifTool reads from each: every XMP property as a structure (-struct), numbers without
    print conversion (-n), and the packet itself as stored (-b -XMP), base64. One process a file."""
    import base64
    import subprocess
    import tempfile
    XMP.mkdir(parents=True, exist_ok=True)
    # xmp-written keeps its own entry in the same manifest.
    entries = {name: entry for name, entry in read_manifest(XMP).items() if name == 'exiftool-written.json'}
    records = []
    with tempfile.TemporaryDirectory() as work:
        perl, tool = exiftool(work)
        for name in XMP_FIXTURES:
            shutil.copyfile(tool / 't' / 'images' / name, XMP / name)
            entries[name] = {
                'origin': f'ExifTool {EXIFTOOL_VERSION}, t/images/{name}, from {EXIFTOOL_URL}', 'licence': EXIFTOOL_LICENCE,
                'producedBy': f'scripts/visual-references.py xmp: copied byte for byte, the tarball checked against SHA-256 {EXIFTOOL_SHA256}',
                'date': TODAY,
            }
        for name, source in XMP_GPS.items():
            (XMP / name).unlink(missing_ok=True)
            run = subprocess.run([perl, str(tool / 'exiftool'), '-o', str(XMP / name)] + XMP_GPS_TAGS + [str(XMP / source)],
                                 capture_output=True, text=True, check=True)
            # ExifTool skips a tag it cannot write with a warning and still writes the file. A minor one is about the source's
            # layout (PNG.png has text after its image data, which ExifTool moves before it) and is kept in the manifest.
            warnings = [w for w in run.stderr.splitlines() if w.strip()]
            if any(not w.startswith('Warning: [minor]') for w in warnings):
                raise SystemExit(f'{name}: {run.stderr.strip()}')
            entries[name] = {
                'origin': f'{source} with a position written by ExifTool {EXIFTOOL_VERSION}', 'licence': EXIFTOOL_LICENCE,
                'producedBy': f'scripts/visual-references.py xmp, ExifTool {EXIFTOOL_VERSION} on Perl: {" ".join(XMP_GPS_TAGS)}'
                              + ''.join(f'; {w.removeprefix("Warning: ").split(" - ")[0]}' for w in warnings),
                'date': TODAY,
            }
        # XMP.jpg's pixels and packet in an AVIF's application/rdf+xml item.
        source = Image.open(XMP / 'XMP.jpg')
        source.save(XMP / 'XMP.avif', xmp=source.info['xmp'])
        entries['XMP.avif'] = {
            'origin': f'XMP.jpg\'s pixels and XMP packet in an application/rdf+xml item, written by libavif {features.version("avif")}',
            'licence': EXIFTOOL_LICENCE, 'producedBy': f'scripts/visual-references.py xmp, Pillow {PIL.__version__}', 'date': TODAY,
        }
        for name in XMP_FIXTURES + list(XMP_GPS) + ['XMP.avif']:
            path = str(XMP / name)
            record = json.loads(subprocess.run([perl, str(tool / 'exiftool'), '-j', '-n', '-G1', '-struct', '-XMP:all', path],
                                               capture_output=True, check=True).stdout)[0]
            packet = json.loads(subprocess.run([perl, str(tool / 'exiftool'), '-j', '-b', '-XMP', path],
                                               capture_output=True, check=True).stdout)[0]
            record['SourceFile'] = name
            # ExifTool writes a packet that is valid UTF-8 as text and anything else as base64; both are kept as base64,
            # which the text's UTF-8 is byte for byte.
            stored = packet.get('XMP')
            record['Packet'] = stored if stored.startswith('base64:') else 'base64:' + base64.b64encode(stored.encode('utf-8')).decode('ascii')
            records.append(record)
    (XMP / 'exiftool.json').write_text(json.dumps(records, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    entries['exiftool.json'] = {
        'origin': 'what ExifTool reads from each file here', 'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py xmp, ExifTool {EXIFTOOL_VERSION} on Perl: -j -n -G1 -struct -XMP:all, '
                      'and -j -b -XMP for the packet ("Packet", base64)',
        'date': TODAY,
    }
    write_manifest(XMP, entries)


def exif_written():
    """What ExifTool reads from the files Pragmatic.Imaging writes, with each file's SHA-256, and from their sources.

    The one command here that runs Pragmatic code, and why the rule above still holds: the files it writes are what is
    checked, not references, and are never committed. ExifTool reads them in a temporary directory; what is committed is
    its reading, all groups, the maker's own included, and the hash that ties the reading to those bytes. A test then
    writes the same files again and fails when their hash is not the one ExifTool read."""
    import hashlib
    import os
    import subprocess
    import tempfile
    tests = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'Pragmatic.Imaging.Tests.csproj'
    sources = [r['SourceFile'] for r in json.loads((EXIF / 'exiftool.json').read_text(encoding='utf-8'))
               if r['SourceFile'].endswith(('.jpg', '.png'))]
    with tempfile.TemporaryDirectory() as work:
        perl, tool = exiftool(Path(work) / 'exiftool')
        written = Path(work) / 'written'
        subprocess.run(['dotnet', 'test', str(tests), '-f', 'net10.0',
                        '--filter', 'FullyQualifiedName~ExifIsWrittenAsExifToolReadsItTests.ExifTool_read_these_very_bytes'],
                       env={**os.environ, 'PRAGMATIC_EXIF_WRITTEN_TO': str(written)}, check=True)
        outputs = sorted(p.relative_to(written).as_posix() for p in written.rglob('*') if p.is_file())
        if not outputs:
            raise SystemExit('the test wrote no file')
        files = [str(EXIF / s) for s in sources] + [str(written / o) for o in outputs]
        # One process a file: ExifTool 13.64 decodes Google's HDR+ maker note differently the second time in a process,
        # the same file read twice included.
        tags = [exiftool_json(subprocess.run([perl, str(tool / 'exiftool'), '-j', '-n', '-G1', '-D', '-u', '-a', '-all', '--System:all', f],
                                          capture_output=True, check=True).stdout)[0] for f in files]
        hashes = {o: hashlib.sha256((written / o).read_bytes()).hexdigest() for o in outputs}
    for record, name in zip(tags, sources + outputs):
        record['SourceFile'] = name
        if name in hashes:
            record['Sha256'] = hashes[name]
    (EXIF / 'exiftool-written.json').write_text(json.dumps(tags, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    entries = read_manifest(EXIF)
    entries['exiftool-written.json'] = {
        'origin': 'what ExifTool reads from the JPEG and PNG fixtures here, and from those files as Pragmatic.Imaging writes '
                  'them with an Artist set and with the GPS removed (the written files are not kept: each record has their SHA-256)',
        'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py exif-written, ExifTool {EXIFTOOL_VERSION} on Perl: -j -n -G1 -D -u -a -all --System:all',
        'date': TODAY,
    }
    write_manifest(EXIF, entries)


# ExifTool's test images carrying IPTC-IIM in a JPEG's Photoshop APP13 segment or a TIFF's tag 33723. FotoStation.jpg and
# AFCP.jpg keep theirs in a trailer after the image, which is not read, and are left out.
IPTC_FIXTURES = ['IPTC.jpg', 'ExifTool.jpg', 'ExifTool.tif', 'GPS.jpg', 'MWG.jpg', 'PhotoMechanic.jpg']
# Files ExifTool writes from them: IPTC.jpg's IPTC in a PNG (a zTXt raw profile, as ImageMagick and ExifTool keep it), and
# text outside ASCII in each character set IIM is read in: UTF-8, declared in 1:90, and Windows-1252 without it, where
# the euro sign tells it from ISO 8859-1.
IPTC_MADE = {
    'IPTC.png': ('PNG.png', ['-tagsFromFile', '{IPTC.jpg}', '-IPTC:all']),
    'Utf8.jpg': ('IPTC.jpg', ['-charset', 'iptc=utf8', '-IPTC:CodedCharacterSet=UTF8', '-IPTC:City=Città',
                              '-IPTC:Caption-Abstract=Ünïcödé — 写真 €']),
    'Latin.jpg': ('IPTC.jpg', ['-charset', 'iptc=latin', '-IPTC:City=Zürich', '-IPTC:Caption-Abstract=Price 5 € — façade']),
}


def iptc_files():
    """The IPTC fixtures, those made from them, and what ExifTool reads from each: every IPTC dataset with its number (-D),
    numbers without print conversion (-n), duplicates (-a). One process a file."""
    import subprocess
    import tempfile
    IPTC.mkdir(parents=True, exist_ok=True)
    # iptc-written keeps its own entry in the same manifest.
    entries = {name: entry for name, entry in read_manifest(IPTC).items() if name == 'exiftool-written.json'}
    records = []
    with tempfile.TemporaryDirectory() as work:
        perl, tool = exiftool(work)
        images = tool / 't' / 'images'
        for name in IPTC_FIXTURES:
            shutil.copyfile(images / name, IPTC / name)
            entries[name] = {
                'origin': f'ExifTool {EXIFTOOL_VERSION}, t/images/{name}, from {EXIFTOOL_URL}', 'licence': EXIFTOOL_LICENCE,
                'producedBy': f'scripts/visual-references.py iptc: copied byte for byte, the tarball checked against SHA-256 {EXIFTOOL_SHA256}',
                'date': TODAY,
            }
        for name, (source, arguments) in IPTC_MADE.items():
            (IPTC / name).unlink(missing_ok=True)
            arguments = [str(images / a[1:-1]) if a.startswith('{') else a for a in arguments]
            run = subprocess.run([perl, str(tool / 'exiftool'), '-o', str(IPTC / name)] + arguments + [str(images / source)],
                                 capture_output=True, text=True, encoding='utf-8', check=True)
            # A minor warning, or one about XMP left as it was (IPTCDigest), is about the source; any other means a tag
            # was not written.
            warnings = [w for w in run.stderr.splitlines() if w.strip()]
            if any(not w.startswith('Warning: [minor]') and 'IPTCDigest' not in w for w in warnings):
                raise SystemExit(f'{name}: {run.stderr.strip()}')
            entries[name] = {
                'origin': f't/images/{source} with IPTC written by ExifTool {EXIFTOOL_VERSION}', 'licence': EXIFTOOL_LICENCE,
                'producedBy': f'scripts/visual-references.py iptc, ExifTool {EXIFTOOL_VERSION} on Perl: '
                              + ' '.join(a.replace(str(images) + '\\', 't/images/').replace(str(images) + '/', 't/images/') for a in arguments)
                              + ''.join(f'; {w.removeprefix("Warning: ").split(" - ")[0]}' for w in warnings),
                'date': TODAY,
            }
        # A multi-picture file, two images and the index between them, for the writers to keep pointing at the second.
        Image.new('RGB', (64, 48), (200, 80, 40)).save(IPTC / 'Mpo.jpg', format='MPO', save_all=True,
                                                         append_images=[Image.new('RGB', (32, 24), (40, 80, 200))])
        entries['Mpo.jpg'] = {
            'origin': 'two flat images, 64x48 and 32x24, as a multi-picture JPEG', 'licence': 'made for these tests',
            'producedBy': f'scripts/visual-references.py iptc, Pillow {PIL.__version__}: save(format="MPO", save_all=True)',
            'date': TODAY,
        }
        for name in IPTC_FIXTURES + list(IPTC_MADE):
            record = exiftool_json(subprocess.run([perl, str(tool / 'exiftool'), '-j', '-n', '-G1', '-D', '-a', '-IPTC:all',
                                                str(IPTC / name)], capture_output=True, check=True).stdout)[0]
            record['SourceFile'] = name
            records.append(record)
    (IPTC / 'exiftool.json').write_text(json.dumps(records, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    entries['exiftool.json'] = {
        'origin': 'what ExifTool reads from each file here', 'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py iptc, ExifTool {EXIFTOOL_VERSION} on Perl: -j -n -G1 -D -a -IPTC:all',
        'date': TODAY,
    }
    write_manifest(IPTC, entries)


# The WebP files the metadata writers write into: with EXIF, with XMP, a bare VP8 and VP8L bitstream, one with alpha and
# one animated, by directory under References.
WEBP_WRITTEN = ['Exif/GPS.webp', 'WebP/lossy-exif.webp', 'Xmp/RIFF.webp', 'WebP/lossy-31x13.webp', 'WebP/lossless-31x13.webp',
                'WebP/lossy-alpha-q75.webp', 'WebP/animated-lossy.webp']


def webp_written():
    """What ExifTool reads from the WebP files Pragmatic.Imaging writes EXIF and XMP into, with each file's SHA-256, and
    from their sources: every group (-all), so the RIFF structure shows. The files written are not kept."""
    import hashlib
    import os
    import subprocess
    import tempfile
    tests = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'Pragmatic.Imaging.Tests.csproj'
    directories = {'Exif': EXIF, 'Xmp': XMP, 'WebP': WEBP}
    sources = {name: directories[name.split('/')[0]] / name.split('/')[1] for name in WEBP_WRITTEN}
    with tempfile.TemporaryDirectory() as work:
        perl, tool = exiftool(Path(work) / 'exiftool')
        written = Path(work) / 'written'
        subprocess.run(['dotnet', 'test', str(tests), '-f', 'net10.0',
                        '--filter', 'FullyQualifiedName~WebpMetadataIsWrittenAsExifToolReadsItTests.ExifTool_read_these_very_bytes'],
                       env={**os.environ, 'PRAGMATIC_WEBP_WRITTEN_TO': str(written)}, check=True)
        outputs = sorted(p.relative_to(written).as_posix() for p in written.rglob('*') if p.is_file())
        if not outputs:
            raise SystemExit('the test wrote no file')
        records = []
        for name, path in {**sources, **{o: written / o for o in outputs}}.items():
            record = exiftool_json(subprocess.run([perl, str(tool / 'exiftool'), '-j', '-n', '-G1', '-a', '-struct', '-all',
                                                   '--System:all', '--File:all', str(path)],
                                                  capture_output=True, check=True).stdout)[0]
            record['SourceFile'] = name
            if name in outputs:
                record['Sha256'] = hashlib.sha256(path.read_bytes()).hexdigest()
            records.append(record)
    (EXIF / 'webp-written.json').write_text(json.dumps(records, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    entries = read_manifest(EXIF)
    entries['webp-written.json'] = {
        'origin': 'what ExifTool reads from WebP fixtures here and in References/Xmp and the WebP decoder tests, and from them '
                  'as Pragmatic.Imaging writes EXIF and XMP into them, removes their GPS or strips them (the written files '
                  'are not kept: each record has their SHA-256)',
        'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py webp-written, ExifTool {EXIFTOOL_VERSION} on Perl: '
                      '-j -n -G1 -a -struct -all --System:all --File:all',
        'date': TODAY,
    }
    write_manifest(EXIF, entries)


# The TIFF files the metadata writers write into: ExifTool's own (big-endian, IPTC and a colour profile in its first
# directory), a two-page one, and one with Exif and GPS directories and a maker note, by directory under References.
TIFF_WRITTEN = ['Exif/ExifTool.tif', 'Tiff/coffee-two-pages.tiff', 'Tiff/custom_dir_EXIF_GPS.tiff']


def tiff_written():
    """What ExifTool reads from the TIFF files Pragmatic.Imaging writes EXIF, XMP and IPTC into, removes the GPS of or
    strips, with each file's SHA-256, and from their sources: every group (-all), every page. The files written are not
    kept."""
    import hashlib
    import os
    import subprocess
    import tempfile
    tests = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'Pragmatic.Imaging.Tests.csproj'
    directories = {'Exif': EXIF, 'Tiff': TIFF}
    sources = {name: directories[name.split('/')[0]] / name.split('/')[1] for name in TIFF_WRITTEN}
    with tempfile.TemporaryDirectory() as work:
        perl, tool = exiftool(Path(work) / 'exiftool')
        written = Path(work) / 'written'
        subprocess.run(['dotnet', 'test', str(tests), '-f', 'net10.0',
                        '--filter', 'FullyQualifiedName~TiffMetadataIsWrittenAsExifToolReadsItTests.ExifTool_read_these_very_bytes'],
                       env={**os.environ, 'PRAGMATIC_TIFF_WRITTEN_TO': str(written)}, check=True)
        outputs = sorted(p.relative_to(written).as_posix() for p in written.rglob('*') if p.is_file())
        if not outputs:
            raise SystemExit('the test wrote no file')
        records = []
        for name, path in {**sources, **{o: written / o for o in outputs}}.items():
            record = exiftool_json(subprocess.run([perl, str(tool / 'exiftool'), '-j', '-n', '-G1', '-a', '-struct', '-all',
                                                   '--System:all', '--File:all', str(path)],
                                                  capture_output=True, check=True).stdout)[0]
            record['SourceFile'] = name
            if name in outputs:
                record['Sha256'] = hashlib.sha256(path.read_bytes()).hexdigest()
            records.append(record)
    (EXIF / 'tiff-written.json').write_text(json.dumps(records, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    entries = read_manifest(EXIF)
    entries['tiff-written.json'] = {
        'origin': 'what ExifTool reads from TIFF fixtures here and in References/Tiff, and from them as Pragmatic.Imaging '
                  'writes EXIF, XMP and IPTC into them, removes their GPS or strips them (the written files are not kept: '
                  'each record has their SHA-256)',
        'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py tiff-written, ExifTool {EXIFTOOL_VERSION} on Perl: '
                      '-j -n -G1 -a -struct -all --System:all --File:all',
        'date': TODAY,
    }
    write_manifest(EXIF, entries)


def iptc_written():
    """What ExifTool reads from the files Pragmatic.Imaging writes IPTC into, with each file's SHA-256, and from their
    sources: every group (-all), so the Photoshop digest and a multi-picture index show. The files written are not kept,
    as for exif-written."""
    import hashlib
    import os
    import subprocess
    import tempfile
    tests = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'Pragmatic.Imaging.Tests.csproj'
    sources = {f'Iptc/{n}': IPTC / n for n in IPTC_FIXTURES + list(IPTC_MADE) + ['Mpo.jpg'] if n.endswith(('.jpg', '.png'))}
    sources.update({f'Exif/{n}': EXIF / n for n in XMP_ADDED_TO})
    with tempfile.TemporaryDirectory() as work:
        perl, tool = exiftool(Path(work) / 'exiftool')
        written = Path(work) / 'written'
        subprocess.run(['dotnet', 'test', str(tests), '-f', 'net10.0',
                        '--filter', 'FullyQualifiedName~IptcIsWrittenAsExifToolReadsItTests.ExifTool_read_these_very_bytes'],
                       env={**os.environ, 'PRAGMATIC_IPTC_WRITTEN_TO': str(written)}, check=True)
        outputs = sorted(p.relative_to(written).as_posix() for p in written.rglob('*') if p.is_file())
        if not outputs:
            raise SystemExit('the test wrote no file')
        records = []
        for name, path in {**sources, **{o: written / o for o in outputs}}.items():
            record = exiftool_json(subprocess.run([perl, str(tool / 'exiftool'), '-j', '-n', '-G1', '-a', '-struct', '-all',
                                                '--System:all', '--File:all', str(path)],
                                               capture_output=True, check=True).stdout)[0]
            record['SourceFile'] = name
            if name in outputs:
                record['Sha256'] = hashlib.sha256(path.read_bytes()).hexdigest()
            records.append(record)
    (IPTC / 'exiftool-written.json').write_text(json.dumps(records, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    entries = read_manifest(IPTC)
    entries['exiftool-written.json'] = {
        'origin': 'what ExifTool reads from the JPEG and PNG files here and two without IPTC, and from them as '
                  'Pragmatic.Imaging writes them: IPTC edited or added, and a multi-picture file whose IPTC lies after its '
                  'index (the written files are not kept: each record has their SHA-256)',
        'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py iptc-written, ExifTool {EXIFTOOL_VERSION} on Perl: '
                      '-j -n -G1 -a -struct -all --System:all --File:all',
        'date': TODAY,
    }
    write_manifest(IPTC, entries)


# The files without XMP that the XMP writer adds a packet to, beside the XMP fixtures it edits.
XMP_ADDED_TO = ['Canon.jpg', 'GPS.png']


def xmp_written():
    """What ExifTool reads from the files Pragmatic.Imaging writes XMP into, with each file's SHA-256, and from their
    sources: every group (-all), so a GPS tag left anywhere shows. The files written are not kept, as for exif-written."""
    import hashlib
    import os
    import subprocess
    import tempfile
    tests = ROOT / 'Pragmatic.Imaging' / 'tests' / 'Pragmatic.Imaging.Tests' / 'Pragmatic.Imaging.Tests.csproj'
    sources = {f'Xmp/{n}': XMP / n for n in XMP_FIXTURES + list(XMP_GPS) if n.endswith(('.jpg', '.png'))}
    sources.update({f'Exif/{n}': EXIF / n for n in XMP_ADDED_TO})
    with tempfile.TemporaryDirectory() as work:
        perl, tool = exiftool(Path(work) / 'exiftool')
        written = Path(work) / 'written'
        subprocess.run(['dotnet', 'test', str(tests), '-f', 'net10.0',
                        '--filter', 'FullyQualifiedName~XmpIsWrittenAsExifToolReadsItTests.ExifTool_read_these_very_bytes'],
                       env={**os.environ, 'PRAGMATIC_XMP_WRITTEN_TO': str(written)}, check=True)
        outputs = sorted(p.relative_to(written).as_posix() for p in written.rglob('*') if p.is_file())
        if not outputs:
            raise SystemExit('the test wrote no file')
        files = {**sources, **{o: written / o for o in outputs}}
        # One process a file, as for exif-written.
        records = []
        for name, path in files.items():
            record = exiftool_json(subprocess.run([perl, str(tool / 'exiftool'), '-j', '-n', '-G1', '-a', '-struct', '-all',
                                                '--System:all', '--File:all', str(path)],
                                               capture_output=True, check=True).stdout)[0]
            record['SourceFile'] = name
            if name in outputs:
                record['Sha256'] = hashlib.sha256(path.read_bytes()).hexdigest()
            records.append(record)
    (XMP / 'exiftool-written.json').write_text(json.dumps(records, indent=1, ensure_ascii=False) + '\n', encoding='utf-8')
    entries = read_manifest(XMP)
    entries['exiftool-written.json'] = {
        'origin': 'what ExifTool reads from the JPEG and PNG files here and two without XMP, and from them as Pragmatic.Imaging '
                  'writes them: XMP edited or added, the GPS removed, and a JPEG whose extended packet carries a position '
                  '(the written files are not kept: each record has their SHA-256)',
        'licence': 'made for these tests',
        'producedBy': f'scripts/visual-references.py xmp-written, ExifTool {EXIFTOOL_VERSION} on Perl: '
                      '-j -n -G1 -a -struct -all --System:all --File:all',
        'date': TODAY,
    }
    write_manifest(XMP, entries)


def analysis():
    """Each photograph's histograms by NumPy, and its difference and perceptual hashes by the ImageHash package: the
    references the managed histogram and hashes are held to. ImageHash converts to grey with Pillow's L (ITU-R 601-2 luma,
    in integers) and resizes with Pillow's Lanczos before it hashes; the hashes are its hex strings, the first pixel's bit
    the most significant."""
    import imagehash
    from importlib.metadata import version
    ANALYSIS.mkdir(parents=True, exist_ok=True)
    photos = {}
    for photo in sorted(p.name for p in PHOTOGRAPHS.glob('*.png')):
        image = Image.open(PHOTOGRAPHS / photo).convert('RGBA')
        rgba = np.asarray(image)
        grey = np.asarray(image.convert('RGB').convert('L'))
        photos[photo] = {
            'red': np.bincount(rgba[..., 0].ravel(), minlength=256).tolist(),
            'green': np.bincount(rgba[..., 1].ravel(), minlength=256).tolist(),
            'blue': np.bincount(rgba[..., 2].ravel(), minlength=256).tolist(),
            'alpha': np.bincount(rgba[..., 3].ravel(), minlength=256).tolist(),
            'luma': np.bincount(grey.ravel(), minlength=256).tolist(),
            'dhash': str(imagehash.dhash(image)),
            'phash': str(imagehash.phash(image)),
        }
    (ANALYSIS / 'analysis.json').write_text(json.dumps(photos, indent=1) + '\n', encoding='utf-8')
    write_manifest(ANALYSIS, {'analysis.json': {
        'origin': 'Photographs/*.png',
        'licence': 'that of each photograph, as References/Photographs/references.json states it',
        'producedBy': f'scripts/visual-references.py analysis, {TOOLS}, ImageHash {version("ImageHash")}: per channel '
                      'numpy.bincount of the RGBA pixels and of Pillow\'s L; imagehash.dhash and imagehash.phash at their '
                      'defaults (8 x 8 bits)',
        'date': TODAY,
    }})


# The reference implementations, as published on npm, with the SHA-1 the registry states for each tarball; and the test
# images their repositories publish, at a fixed commit.
PLACEHOLDER_ORACLES = {
    'blurhash': ('2.0.5', 'efde729fc14a2f03571a6aa91b49cba80d1abe4b'),
    'thumbhash': ('0.1.1', 'bd2b8616fc043f2b17151dfce0cce1408e0ebbeb'),
}
BLURHASH_IMAGES = 'https://raw.githubusercontent.com/woltapp/blurhash/712a47f946b98c30097eb1ada086ea00b18681ec/Swift/BlurHashTest/'
THUMBHASH_IMAGES = 'https://raw.githubusercontent.com/evanw/thumbhash/a652ce6ed691242f459f468f0a8756cda3b90a82/examples/'
BLURHASH_COMPONENTS = [[4, 3], [9, 9], [1, 1]]


def placeholders():
    """BlurHash and ThumbHash of the test images their repositories publish, and what each decodes to: the references the
    managed encoders and decoders are held to. Each image is decoded here by Pillow to 8-bit RGBA and written as a PNG, and
    those pixels are what the oracles and the tests read; ThumbHash's input is that image made to fit 100 x 100 by Pillow's
    Lanczos, as ThumbHash takes no larger.

    BlurHash's implementations disagree on one point. Algorithm.md names the Swift encoder its reference, and Swift and C take
    the largest magnitude of the AC components as the maximum; the TypeScript one, published on npm, takes the largest signed
    value, and writes another string wherever the largest magnitude is a negative component. The reference string here is the
    specification's, by the pure-Python port of the Swift encoder (blurhash on PyPI, which cannot be the C one's Python
    binding: that needs a C compiler); the TypeScript string is kept beside it. The decoders agree, and the pixels are the npm
    decoder's of the specification's string. ThumbHash's reference is evanw's JavaScript, run by Node."""
    import hashlib
    import io
    import subprocess
    import tarfile
    from importlib.metadata import version as installed_version
    import blurhash as swift_port
    PLACEHOLDERS.mkdir(parents=True, exist_ok=True)
    work = ROOT / 'artifacts' / 'placeholder-oracles'
    if work.exists():
        shutil.rmtree(work)
    work.mkdir(parents=True)

    packages = {}
    for package, (version, sha1) in PLACEHOLDER_ORACLES.items():
        data = urllib.request.urlopen(f'https://registry.npmjs.org/{package}/-/{package}-{version}.tgz').read()
        if hashlib.sha1(data).hexdigest() != sha1:
            sys.exit(f'{package} {version}: the tarball is not the one the registry published')
        with tarfile.open(fileobj=io.BytesIO(data)) as archive:
            archive.extractall(work / package, filter='data')
        packages[package] = work / package / 'package'

    sources = {f'pic{i}': (BLURHASH_IMAGES + f'pic{i}.png', 'woltapp/blurhash', 'MIT, the licence of woltapp/blurhash (License.md)')
               for i in range(1, 7)}
    sources['flower'] = (THUMBHASH_IMAGES + 'flower.jpg', 'evanw/thumbhash', 'MIT, the licence of evanw/thumbhash (LICENSE.md)')
    images = {}
    for name, (url, _, _) in sources.items():
        images[name] = Image.open(io.BytesIO(urllib.request.urlopen(url).read())).convert('RGBA')
    # ThumbHash's alpha path, which none of the published images takes: the flower with a horizontal alpha ramp.
    flower = images['flower'].copy()
    ramp = np.asarray(flower).copy()
    ramp[..., 3] = (np.arange(flower.width) * 255 // (flower.width - 1)).astype(np.uint8)[None, :]
    images['flower-alpha'] = Image.fromarray(ramp, 'RGBA')

    job = []
    specification = {}
    for name, image in images.items():
        small = image.copy()
        small.thumbnail((100, 100), Image.LANCZOS)
        image.save(PLACEHOLDERS / f'{name}.png')
        small.save(PLACEHOLDERS / f'{name}-100.png')
        (work / f'{name}.rgba').write_bytes(image.tobytes())
        (work / f'{name}-100.rgba').write_bytes(small.tobytes())
        rgb = np.asarray(image)[..., :3].tolist()
        specification[name] = {f'{x}x{y}': swift_port.encode(rgb, x, y) for x, y in BLURHASH_COMPONENTS}
        job.append({'name': name, 'rgba': str(work / f'{name}.rgba'), 'width': image.width, 'height': image.height,
                    'blurhash': BLURHASH_COMPONENTS, 'decode': list(specification[name].values()), 'thumbhash': False})
        job.append({'name': f'{name}-100', 'rgba': str(work / f'{name}-100.rgba'), 'width': small.width, 'height': small.height,
                    'blurhash': [], 'decode': [], 'thumbhash': True})
    (work / 'job.json').write_text(json.dumps(job), encoding='utf-8')
    node = shutil.which('node') or sys.exit('node is not on the path')
    output = subprocess.run([node, str(ROOT / 'scripts' / 'placeholder-oracle.mjs'), str(packages['blurhash']),
                             str(packages['thumbhash']), str(work / 'job.json')], check=True, capture_output=True).stdout
    results = json.loads(output)

    import base64
    summary = {}
    for name in images:
        entry = {'blurhash': specification[name], 'blurhashTypeScript': results[name]['blurhash']}
        for components, hash in specification[name].items():
            decoded = np.frombuffer(base64.b64decode(results[name]['decoded'][hash]), dtype=np.uint8).reshape(32, 32, 4)
            Image.fromarray(decoded, 'RGBA').save(PLACEHOLDERS / f'{name}-blurhash-{components}.png')
        thumb = results[f'{name}-100']['thumbhash']
        entry['thumbhash'] = {'hash': thumb['hash'], 'average': thumb['average'], 'aspectRatio': thumb['aspectRatio']}
        decoded = np.frombuffer(base64.b64decode(thumb['decoded']), dtype=np.uint8).reshape(thumb['height'], thumb['width'], 4)
        Image.fromarray(decoded, 'RGBA').save(PLACEHOLDERS / f'{name}-thumbhash.png')
        summary[name] = entry
    (PLACEHOLDERS / 'placeholders.json').write_text(json.dumps(summary, indent=1) + '\n', encoding='utf-8')

    oracle = (f'scripts/visual-references.py placeholders, Pillow {PIL.__version__}, NumPy {np.__version__}, Node '
              f'{subprocess.run([node, "--version"], check=True, capture_output=True, text=True).stdout.strip()}, npm blurhash '
              f'{PLACEHOLDER_ORACLES["blurhash"][0]} (woltapp/blurhash/TypeScript) and npm thumbhash {PLACEHOLDER_ORACLES["thumbhash"][0]} '
              f'(evanw/thumbhash) run by scripts/placeholder-oracle.mjs, PyPI blurhash {installed_version("blurhash")} (halcy/blurhash-python, '
              'a port of the Swift reference encoder)')
    entries = {}
    for name in images:
        url, repository, licence = sources['flower' if name == 'flower-alpha' else name]
        origin = f'{url}, decoded by Pillow to RGBA' + (', alpha set to a ramp from 0 to 255 across' if name == 'flower-alpha' else '')
        entries[f'{name}.png'] = {'origin': origin, 'licence': licence, 'producedBy': oracle, 'date': TODAY}
        entries[f'{name}-100.png'] = {'origin': f'{name}.png made to fit 100 x 100 by Pillow\'s Lanczos (Image.thumbnail)',
                                      'licence': licence, 'producedBy': oracle, 'date': TODAY}
        entries[f'{name}-thumbhash.png'] = {'origin': f'{name}-100.png, its ThumbHash decoded by thumbHashToRGBA',
                                            'licence': licence, 'producedBy': oracle, 'date': TODAY}
        for components in specification[name]:
            entries[f'{name}-blurhash-{components}.png'] = {
                'origin': f'{name}.png, its BlurHash of {components} components (the specification\'s) decoded at 32 x 32 by the '
                          'npm decode()',
                'licence': licence, 'producedBy': oracle, 'date': TODAY}
    entries['placeholders.json'] = {'origin': 'every image here', 'licence': 'MIT, that of each image',
                                    'producedBy': oracle + ': "blurhash" by the Python port\'s encode(), "blurhashTypeScript" by '
                                                  'the npm encode(), at each component count; rgbaToThumbHash, '
                                                  'thumbHashToAverageRGBA and thumbHashToApproximateAspectRatio',
                                    'date': TODAY}
    write_manifest(PLACEHOLDERS, entries)


# The crop sizes asked of each photograph: a square, a wide strip and a tall one, each smaller than every photograph.
SMARTCROP_SIZES = [[200, 200], [280, 120], [120, 280]]


def attention_map(image, width, height):
    """libvips's attention score on the 32-pixel copy, blurred, rebuilt from the operations smartcrop.c (8.18) chains in
    vips_smartcrop_attention, and the cell of its maximum. smartcrop does not return the map; the caller checks that this
    one's maximum is the point smartcrop reports, so the rebuild is libvips's."""
    import math
    import pyvips
    hscale, vscale = 32.0 / image.width, 32.0 / image.height
    sigma = max(math.sqrt((width * hscale) ** 2 + (height * vscale) ** 2) / 10, 1.0)
    xyz = image.resize(hscale, vscale=vscale).colourspace('xyz')[0:3]
    luminance = xyz[1]
    laplacian = pyvips.Image.new_from_array([[0, -1, 0], [-1, 4, -1], [0, -1, 0]])
    edges = (luminance.conv(laplacian, precision='integer') * 5).abs()
    magnitude = (xyz[0] ** 2 + xyz[1] ** 2 + xyz[2] ** 2) ** 0.5
    skin = ((((xyz / magnitude) - [0.78, 0.57, 0.44]) ** 2).bandmean() * 3) ** 0.5 * -100 + 100
    bright = luminance > 5.0
    score = (edges + bright.ifthenelse(skin, 0) + bright.ifthenelse(xyz.colourspace('lab')[1], 0)).gaussblur(sigma)
    values = np.ndarray(buffer=score.cast('float').write_to_memory(), dtype=np.float32, shape=(score.height, score.width))
    _, best = score.max(x=True, y=True)
    return values, (best['x'], best['y']), (hscale, vscale)


def smartcrop():
    """Where libvips's smartcrop puts a crop of each size on each photograph, by entropy and by attention, the attention
    centre it found, and its blurred attention map: the references the managed smart crop is held to. libvips 8.18 is the
    reference both strategies come from (attention adapted, in libvips's words, from sharp and smartcrop.js)."""
    import pyvips
    from importlib.metadata import version as installed_version
    SMARTCROP.mkdir(parents=True, exist_ok=True)
    results = {}
    for photo in sorted(p.name for p in PHOTOGRAPHS.glob('*.png')):
        image = pyvips.Image.new_from_file(str(PHOTOGRAPHS / photo), access='sequential').copy_memory()
        entry = {'width': image.width, 'height': image.height, 'bands': image.bands, 'crops': []}
        for width, height in SMARTCROP_SIZES:
            entropy = image.smartcrop(width, height, interesting='entropy')
            attention, outputs = image.smartcrop(width, height, interesting='attention', attention_x=True, attention_y=True)
            values, (cell_x, cell_y), (hscale, vscale) = attention_map(image, width, height)
            if (int(cell_x / hscale), int(cell_y / vscale)) != (outputs['attention_x'], outputs['attention_y']):
                sys.exit(f'{photo} {width}x{height}: the rebuilt attention map does not peak where smartcrop says')
            entry['crops'].append({
                'width': width, 'height': height,
                # A crop's offset is where the input's origin lies in it: the crop's left and top, negated.
                'entropy': {'left': -entropy.xoffset, 'top': -entropy.yoffset},
                'attention': {'left': -attention.xoffset, 'top': -attention.yoffset,
                              'x': outputs['attention_x'], 'y': outputs['attention_y'],
                              'map': [round(float(v), 3) for v in values.ravel()]},
            })
        results[photo] = entry
    (SMARTCROP / 'smartcrop.json').write_text(json.dumps(results, indent=1) + '\n', encoding='utf-8')
    write_manifest(SMARTCROP, {'smartcrop.json': {
        'origin': 'Photographs/*.png',
        'licence': 'that of each photograph, as References/Photographs/references.json states it',
        'producedBy': f'scripts/visual-references.py smartcrop, pyvips {installed_version("pyvips")} on libvips '
                      f'{pyvips.version(0)}.{pyvips.version(1)}.{pyvips.version(2)}: Image.smartcrop(width, height, '
                      f'interesting="entropy" and "attention"), the crop\'s left and top (its xoffset and yoffset, negated), and '
                      f'attention_x/attention_y; "map" is the blurred 32 x 32 attention score, rebuilt from smartcrop.c\'s '
                      f'operations and checked to peak at smartcrop\'s own point',
        'date': TODAY,
    }})


def jpeg_files():
    """JPEG files libjpeg-turbo wrote through Pillow, one of each kind the managed decoder reads: the three chroma
    subsamplings, restart intervals, progressive, and greyscale. The decoder is held to itself on them, banded against whole
    planes, so what matters is the variety of their structure; their sides are not multiples of a block, so the last MCU row
    and column are partial."""
    JPEG.mkdir(parents=True, exist_ok=True)
    # The files jpeg-kinds wrote stay: they come from other tools, and this command does not make them again.
    kinds = {file: entry for file, entry in read_manifest(JPEG).items() if entry['producedBy'].startswith('scripts/visual-references.py jpeg-kinds')}
    for old in JPEG.glob('*.jpg'):
        if old.name not in kinds:
            old.unlink()
    entries = {}
    tools = f'Pillow {PIL.__version__} on libjpeg-turbo {features.version("libjpeg_turbo")}, NumPy {np.__version__}'
    crop = Image.fromarray(data.chelsea()[40:191, 100:303])
    how = 'a 203 x 151 crop of skimage.data.chelsea'

    def save(file, image, what, **options):
        image.save(JPEG / file, 'JPEG', **options)
        settings = ', '.join(f'{key}={value!r}' for key, value in sorted(options.items()))
        entries[file] = {
            'origin': f'scikit-image {skimage.__version__}, skimage.data.chelsea',
            'licence': SOURCES['chelsea'][2],
            'producedBy': f'scripts/visual-references.py jpeg, {tools}: {what}, saved with {settings}',
            'date': TODAY,
        }

    save('chelsea-444.jpg', crop, how, quality=90, subsampling='4:4:4')
    save('chelsea-422.jpg', crop, how, quality=90, subsampling='4:2:2')
    save('chelsea-420.jpg', crop, how, quality=90, subsampling='4:2:0')
    save('chelsea-420-restart.jpg', crop, how, quality=90, subsampling='4:2:0', restart_marker_blocks=5)
    save('chelsea-422-restart-rows.jpg', crop, how, quality=90, subsampling='4:2:2', restart_marker_rows=1)
    save('chelsea-420-progressive.jpg', crop, how, quality=90, subsampling='4:2:0', progressive=True)
    grey = crop.convert('L')
    save('chelsea-grey.jpg', grey, how + ', in Pillow\'s luma (mode L)', quality=90)
    save('chelsea-grey-restart.jpg', grey, how + ', in Pillow\'s luma (mode L)', quality=90, restart_marker_blocks=7)
    write_manifest(JPEG, {**kinds, **entries})


# TurboJPEG writes the four-component files: cjpeg reads no CMYK input. The separation is the plain one an uncalibrated reader
# undoes, so the file holds a black channel that is not empty. TurboJPEG writes the values it is given; the Adobe marker it adds
# tells a reader they are inverted, so they are given inverted.
TURBOJPEG_CMYK = r'''
#include <stdio.h>
#include <stdlib.h>
#include <turbojpeg.h>

static void write_jpeg(const unsigned char *cmyk, int w, int h, int colorspace, const char *path)
{
  tjhandle tj = tj3Init(TJINIT_COMPRESS);
  tj3Set(tj, TJPARAM_QUALITY, 90);
  tj3Set(tj, TJPARAM_SUBSAMP, TJSAMP_444);
  tj3Set(tj, TJPARAM_COLORSPACE, colorspace);
  unsigned char *out = NULL;
  size_t size = 0;
  if (tj3Compress8(tj, cmyk, w, 0, h, TJPF_CMYK, &out, &size) != 0) { fprintf(stderr, "%s\n", tj3GetErrorStr(tj)); exit(1); }
  FILE *f = fopen(path, "wb");
  fwrite(out, 1, size, f);
  fclose(f);
  tj3Free(out);
  tj3Destroy(tj);
}

int main(int argc, char **argv)
{
  int w, h, maxval;
  FILE *f = fopen(argv[1], "rb");
  if (!f || fscanf(f, "P6 %d %d %d", &w, &h, &maxval) != 3 || maxval != 255) return 1;
  fgetc(f);
  unsigned char *rgb = malloc((size_t)w * h * 3), *cmyk = malloc((size_t)w * h * 4);
  if (fread(rgb, 3, (size_t)w * h, f) != (size_t)w * h) return 1;
  for (size_t i = 0; i < (size_t)w * h; i++)
  {
    /* K = 1 - max(R, G, B), C = (1 - R - K) / (1 - K): what R = (1 - C)(1 - K) gives back. Stored inverted, 255 for no ink, as an
       Adobe file holds it and every reader of its APP14 marker expects: the inverted C is R / max, the inverted K is max. */
    int r = rgb[i * 3], g = rgb[i * 3 + 1], b = rgb[i * 3 + 2];
    int max = r > g ? (r > b ? r : b) : (g > b ? g : b);
    cmyk[i * 4] = (unsigned char)(max == 0 ? 255 : (r * 255 + max / 2) / max);
    cmyk[i * 4 + 1] = (unsigned char)(max == 0 ? 255 : (g * 255 + max / 2) / max);
    cmyk[i * 4 + 2] = (unsigned char)(max == 0 ? 255 : (b * 255 + max / 2) / max);
    cmyk[i * 4 + 3] = (unsigned char)max;
  }
  write_jpeg(cmyk, w, h, TJCS_CMYK, argv[2]);
  write_jpeg(cmyk, w, h, TJCS_YCCK, argv[3]);
  return 0;
}
'''

JPEG_KINDS_IMAGE = 'alpine:3.22'


def jpeg_kinds():
    """JPEG files of the kinds Pillow does not write, from libjpeg-turbo's own tools in a container (Docker on the path):
    arithmetic coding, sequential, progressive and with restart intervals; 12-bit samples, sequential and progressive; CMYK
    and YCCK; three components stored as RGB (an Adobe marker with transform 0, components named R, G and B). With each
    12-bit file, djpeg's decode of it, a 16-bit PPM of 12-bit values: the reference the managed decoder is
    held to, where Skia reads it at 8 bits or not at all. The other kinds are held to Skia's decode at test time. The crop is
    the one `jpeg` uses, so its files stay as they are."""
    import subprocess
    import tempfile

    JPEG.mkdir(parents=True, exist_ok=True)
    crop = data.chelsea()[40:191, 100:303]
    height, width = crop.shape[:2]
    how = 'a 203 x 151 crop of skimage.data.chelsea'
    with tempfile.TemporaryDirectory() as work:
        work = Path(work)
        (work / 'crop.ppm').write_bytes(f'P6 {width} {height} 255\n'.encode() + crop.astype(np.uint8).tobytes())
        (work / 'crop16.ppm').write_bytes(f'P6 {width} {height} 65535\n'.encode() + (crop.astype(np.uint16) * 257).astype('>u2').tobytes())
        (work / 'cmyk.c').write_text(TURBOJPEG_CMYK, encoding='ascii')
        cjpeg = {
            'chelsea-420-arithmetic.jpg': '-quality 90 -sample 2x2 -arithmetic crop.ppm',
            'chelsea-420-arithmetic-progressive.jpg': '-quality 90 -sample 2x2 -arithmetic -progressive crop.ppm',
            'chelsea-420-arithmetic-restart.jpg': '-quality 90 -sample 2x2 -arithmetic -restart 5B crop.ppm',
            'chelsea-420-12bit.jpg': '-quality 90 -sample 2x2 -precision 12 crop16.ppm',
            'chelsea-420-12bit-progressive.jpg': '-quality 90 -sample 2x2 -precision 12 -progressive crop16.ppm',
            'chelsea-rgb.jpg': '-quality 90 -rgb crop.ppm',
        }
        twelve = [file for file in cjpeg if '12bit' in file]
        script = ['set -e', 'apk add -q libjpeg-turbo-utils libjpeg-turbo-dev gcc musl-dev >/dev/null', 'cd /work',
                  'cjpeg -version 2>&1 | head -1 > version.txt']
        script += [f'cjpeg {options} > {file}' for file, options in cjpeg.items()]
        script += ['gcc -O2 -o cmyk cmyk.c -lturbojpeg', './cmyk crop.ppm chelsea-cmyk.jpg chelsea-ycck.jpg']
        script += [f'djpeg -pnm {file} > {file[:-4]}.djpeg.ppm' for file in twelve]
        (work / 'make.sh').write_text('\n'.join(script) + '\n', encoding='ascii', newline='\n')
        subprocess.run(['docker', 'run', '--rm', '-v', f'{work}:/work', JPEG_KINDS_IMAGE, 'sh', '/work/make.sh'], check=True)
        version = (work / 'version.txt').read_text(encoding='ascii').strip()

        entries = read_manifest(JPEG)
        tools = f'{version} in the Docker image {JPEG_KINDS_IMAGE}'

        def entry(what):
            return {
                'origin': f'scikit-image {skimage.__version__}, skimage.data.chelsea',
                'licence': SOURCES['chelsea'][2],
                'producedBy': f'scripts/visual-references.py jpeg-kinds, {tools}: {what}',
                'date': TODAY,
            }

        for file, options in cjpeg.items():
            shutil.copyfile(work / file, JPEG / file)
            depth = 'its 16-bit PPM (each sample times 257)' if '12bit' in file else 'its PPM'
            entries[file] = entry(f'{how}, {depth} written by cjpeg {options.rsplit(" ", 1)[0]}')
        for file in twelve:
            decoded = f'{file[:-4]}.djpeg.ppm'
            shutil.copyfile(work / decoded, JPEG / decoded)
            entries[decoded] = entry(f'djpeg -pnm {file}: libjpeg-turbo\'s decode of it, 12-bit samples in a 16-bit PPM (maxval 4095)')
        for file, space in (('chelsea-cmyk.jpg', 'TJCS_CMYK'), ('chelsea-ycck.jpg', 'TJCS_YCCK')):
            shutil.copyfile(work / file, JPEG / file)
            entries[file] = entry(f'{how}, separated into CMYK (K = 1 - max(R, G, B), C = (1 - R - K) / (1 - K)), '
                                  f'stored inverted as Adobe files are, and written by tj3Compress8 from TJPF_CMYK with TJPARAM_COLORSPACE={space}, quality 90, 4:4:4 '
                                  '(scripts/visual-references.py, TURBOJPEG_CMYK)')
    write_manifest(JPEG, entries)


FONT_OUTLINE_GLYPHS = 1500


def glyph_geometry(path, count):
    """Each glyph's outline as fontTools reads it, summed up: its bounds and its area, the geometry a decoder must give.
    A composite is decomposed by the glyf table's rules (Glyph.getCoordinates: each component through its offset and
    transform), and the whole glyph placed by the left side bearing of hmtx, moved by that less its own xMin, as FreeType
    places a glyph. Drawing a composite through fontTools' glyph set would instead place each component by its own side
    bearing, which no renderer does (DejaVu Sans Bold's uni0624 by one unit)."""
    from fontTools.pens.areaPen import AreaPen
    from fontTools.pens.boundsPen import BoundsPen
    from fontTools.ttLib import TTFont
    from fontTools.ttLib.tables import ttProgram
    from fontTools.ttLib.tables._g_l_y_f import Glyph

    font = TTFont(path)
    glyf = font['glyf']
    result = []
    for name in font.getGlyphOrder()[:count]:
        glyph = glyf[name]
        if glyph.numberOfContours == 0:
            result.append(None)
            continue
        coordinates, ends, flags = glyph.getCoordinates(glyf)
        simple = Glyph()
        simple.numberOfContours = len(ends)
        simple.coordinates = coordinates
        simple.endPtsOfContours = ends
        simple.flags = flags
        simple.program = ttProgram.Program()
        simple.program.fromBytecode(b'')
        offset = font['hmtx'][name][1] - glyph.xMin
        bounds = BoundsPen(None)
        simple.draw(bounds, glyf, offset)
        area = AreaPen(None)
        simple.draw(area, glyf, offset)
        result.append(None if bounds.bounds is None else [*bounds.bounds, round(area.value, 3)])
    return result


def fonts():
    """The fonts the font parser and the glyph outlines are tested on. DejaVu Sans and DejaVu Sans Bold as matplotlib ships
    them, copied whole with their licence: TrueType outlines, a format 4 cmap and kerning. And a font with CFF outlines, which
    matplotlib does not ship: fontTools draws each glyph of a Latin subset of DejaVu Sans into a Type 2 charstring (its
    quadratic curves raised to cubics, which is exact) and builds an OpenType CFF font around them. The Bitstream Vera licence
    lets a font be modified only under a name without "Bitstream" or "Vera", so it is named Pragmatic CFF Test Sans."""
    import matplotlib
    import fontTools
    from fontTools.fontBuilder import FontBuilder
    from fontTools.pens.t2CharStringPen import T2CharStringPen
    from fontTools.subset import Options, Subsetter
    from fontTools.ttLib import TTFont

    FONTS.mkdir(parents=True, exist_ok=True)
    source = Path(matplotlib.__file__).parent / 'mpl-data' / 'fonts' / 'ttf'
    licence = 'Bitstream Vera Fonts licence with public-domain DejaVu changes (LICENSE_DEJAVU beside it)'
    origin = f'matplotlib {matplotlib.__version__}, mpl-data/fonts/ttf'
    entries = {}
    shutil.copyfile(source / 'LICENSE_DEJAVU', FONTS / 'LICENSE_DEJAVU')
    entries['LICENSE_DEJAVU'] = {'origin': origin, 'licence': licence,
                                 'producedBy': 'scripts/visual-references.py fonts: the licence of the DejaVu fonts, kept beside them as it requires',
                                 'date': TODAY}
    for file in ('DejaVuSans.ttf', 'DejaVuSans-Bold.ttf'):
        shutil.copyfile(source / file, FONTS / file)
        entries[file] = {'origin': origin, 'licence': licence, 'producedBy': f'scripts/visual-references.py fonts: {file} as matplotlib ships it',
                         'date': TODAY}
        outlines = file.replace('.ttf', '.outlines.json')
        (FONTS / outlines).write_text(json.dumps(glyph_geometry(FONTS / file, FONT_OUTLINE_GLYPHS)) + '\n', encoding='utf-8')
        entries[outlines] = {'origin': f'{origin}, {file}', 'licence': licence,
                             'producedBy': f'scripts/visual-references.py fonts, fontTools {fontTools.version}: for each of the first '
                                           f'{FONT_OUTLINE_GLYPHS} glyphs, [xMin, yMin, xMax, yMax, area] of its outline in font units, by '
                                           'BoundsPen (the curve\'s own bounds, not its control points\') and AreaPen (signed, negative for '
                                           'a clockwise outline), the glyph placed by hmtx\'s left side bearing as fontTools and FreeType '
                                           'place it; null for a glyph without contours',
                             'date': TODAY}

    font = TTFont(source / 'DejaVuSans.ttf')
    options = Options()
    options.notdef_outline = True
    subsetter = Subsetter(options)
    subsetter.populate(unicodes=list(range(0x20, 0x7F)) + list(range(0xA0, 0x100)))
    subsetter.subset(font)
    glyph_order = font.getGlyphOrder()
    glyphs = font.getGlyphSet()
    metrics = {name: font['hmtx'][name] for name in glyph_order}
    charstrings = {}
    for name in glyph_order:
        pen = T2CharStringPen(metrics[name][0], glyphs)
        glyphs[name].draw(pen)
        charstrings[name] = pen.getCharString()

    name = 'Pragmatic CFF Test Sans'
    builder = FontBuilder(font['head'].unitsPerEm, isTTF=False)
    builder.setupGlyphOrder(glyph_order)
    builder.setupCharacterMap(font.getBestCmap())
    builder.setupCFF('PragmaticCFFTestSans', {'FullName': name, 'FamilyName': name}, charstrings, {})
    builder.setupHorizontalMetrics(metrics)
    builder.setupHorizontalHeader(ascent=font['hhea'].ascent, descent=font['hhea'].descent)
    builder.setupNameTable({'familyName': name, 'styleName': 'Regular'})
    builder.setupOS2(sTypoAscender=font['OS/2'].sTypoAscender, sTypoDescender=font['OS/2'].sTypoDescender, usWinAscent=font['OS/2'].usWinAscent,
                     usWinDescent=font['OS/2'].usWinDescent)
    builder.setupPost()
    # Subroutinized, as real CFF fonts are: the charstrings call local and global subroutines for the runs they share.
    import compreffor
    builder.save(FONTS / 'PragmaticCffTestSans.otf')
    built = TTFont(FONTS / 'PragmaticCffTestSans.otf')
    compreffor.compress(built)
    built.save(FONTS / 'PragmaticCffTestSans.otf')
    entries['PragmaticCffTestSans.otf'] = {
        'origin': f'{origin}, DejaVuSans.ttf', 'licence': licence + ', renamed as it requires of a modified font',
        'producedBy': f'scripts/visual-references.py fonts, fontTools {fontTools.version}: DejaVu Sans subset to U+0020-007E and '
                      'U+00A0-00FF, each glyph drawn into a T2CharStringPen, built by FontBuilder as an OpenType CFF font named '
                      f'"{name}", then subroutinized by compreffor {compreffor.__version__}',
        'date': TODAY,
    }
    outlines = 'PragmaticCffTestSans.outlines.json'
    (FONTS / outlines).write_text(json.dumps(cff_geometry(FONTS / 'PragmaticCffTestSans.otf')) + '\n', encoding='utf-8')
    entries[outlines] = {'origin': f'{origin}, DejaVuSans.ttf', 'licence': licence,
                         'producedBy': f'scripts/visual-references.py fonts, fontTools {fontTools.version}: for each glyph of '
                                       'PragmaticCffTestSans.otf, [xMin, yMin, xMax, yMax, area] of its outline in font units, by '
                                       'BoundsPen and AreaPen through fontTools\' own charstring interpreter; null for a glyph without contours',
                         'date': TODAY}
    write_manifest(FONTS, entries)


def cff_geometry(path):
    """Each glyph of a CFF font as fontTools' charstring interpreter draws it: its bounds and its signed area."""
    from fontTools.pens.areaPen import AreaPen
    from fontTools.pens.boundsPen import BoundsPen
    from fontTools.ttLib import TTFont

    font = TTFont(path)
    glyphs = font.getGlyphSet()
    result = []
    for name in font.getGlyphOrder():
        bounds = BoundsPen(glyphs)
        glyphs[name].draw(bounds)
        area = AreaPen(glyphs)
        glyphs[name].draw(area)
        result.append(None if bounds.bounds is None else [*bounds.bounds, round(area.value, 3)])
    return result


def pdf_fonts():
    """Font programs for the PDF renderer's readers that matplotlib does not ship, both from DejaVu Sans and both named anew,
    as the Bitstream Vera licence asks of a modified font.

    Pragmatic Type1 Test Sans: the Latin subset `fonts` makes its CFF font from, each glyph scaled to the 1000-unit em of
    Type 1 and drawn through fontTools' BasePen (its quadratic curves raised to cubics) into hsbw, rmoveto, rlineto,
    rrcurveto, closepath and endchar, compiled by fontTools' T1CharString. Aacute is instead a seac of A and acute, and
    hyphen a hand-drawn bar whose top is a flex through the standard Subrs 0-2, the two constructs the outlines alone never
    use. Written by fontTools' t1Lib as a PDF embeds it: clear text, then the eexec-encrypted private part with each
    charstring encrypted again, then the zeros and cleartomark.

    Pragmatic CFF Seac Test Sans: an OpenType font with CFF outlines built by fontTools' FontBuilder holding space, A, H,
    acute drawn by T2CharStringPen, and Aacute as a Type 2 endchar with the four seac operands."""
    import matplotlib
    import fontTools
    from fontTools.fontBuilder import FontBuilder
    from fontTools.misc.psCharStrings import T1CharString, T2CharString
    from fontTools.pens.basePen import BasePen
    from fontTools.pens.t2CharStringPen import T2CharStringPen
    from fontTools.pens.transformPen import TransformPen
    from fontTools.subset import Options, Subsetter
    from fontTools.t1Lib import ND_values, PD_values, RD_value, StandardEncoding, T1Font, std_subrs
    from fontTools.ttLib import TTFont

    FONTS.mkdir(parents=True, exist_ok=True)
    source = Path(matplotlib.__file__).parent / 'mpl-data' / 'fonts' / 'ttf'
    licence = 'Bitstream Vera Fonts licence with public-domain DejaVu changes (LICENSE_DEJAVU beside it)'
    origin = f'matplotlib {matplotlib.__version__}, mpl-data/fonts/ttf'

    font = TTFont(source / 'DejaVuSans.ttf')
    options = Options()
    options.notdef_outline = True
    subsetter = Subsetter(options)
    subsetter.populate(unicodes=list(range(0x20, 0x7F)) + list(range(0xA0, 0x100)))
    subsetter.subset(font)
    class Type1Pen(BasePen):
        """Relative, rounded moves and curves after an hsbw with no side bearing: the point the glyph is drawn from is its origin."""

        def __init__(self, glyph_set, width):
            super().__init__(glyph_set)
            self.program = [0, width, 'hsbw']
            self.at = (0, 0)

        def relative(self, point):
            x, y = round(point[0]), round(point[1])
            delta = [x - self.at[0], y - self.at[1]]
            self.at = (x, y)
            return delta

        def _moveTo(self, point):
            self.program += [*self.relative(point), 'rmoveto']

        def _lineTo(self, point):
            self.program += [*self.relative(point), 'rlineto']

        def _curveToOne(self, first, second, end):
            self.program += [*self.relative(first), *self.relative(second), *self.relative(end), 'rrcurveto']

        def _closePath(self):
            self.program.append('closepath')

    scale = 1000 / font['head'].unitsPerEm
    glyphs = font.getGlyphSet()
    charstrings = {}
    for name in font.getGlyphOrder():
        pen = Type1Pen(glyphs, round(font['hmtx'][name][0] * scale))
        glyphs[name].draw(TransformPen(pen, (scale, 0, 0, scale, 0, 0)))
        charstrings[name] = T1CharString(program=pen.program + ['endchar'])

    def width(glyph):
        return round(font['hmtx'][glyph][0] * scale)

    # The accent centred over the base and lifted to clear a capital; StandardEncoding codes 65 (A) and 194 (acute).
    accent_x, accent_y = round((width('A') - width('acute')) / 2), 200
    charstrings['Aacute'] = T1CharString(program=[0, width('Aacute'), 'hsbw', 0, accent_x, accent_y, 65, 194, 'seac'])
    # A bar from (100, 200) to (500, 300) whose top runs back to x 100 as a flex (Type 1 spec §8.3): the reference point
    # (300, 300), then the six points of its two curves, each an rmoveto followed by Subr 2, then Subr 0 with the depth
    # and the end point.
    charstrings['hyphen'] = T1CharString(program=[
        0, width('hyphen'), 'hsbw', 100, 200, 'rmoveto', 400, 0, 'rlineto', 0, 100, 'rlineto', 1, 'callsubr',
        -200, 0, 'rmoveto', 2, 'callsubr', 200, 50, 'rmoveto', 2, 'callsubr', -100, 50, 'rmoveto', 2, 'callsubr',
        -100, 0, 'rmoveto', 2, 'callsubr', -100, 0, 'rmoveto', 2, 'callsubr', -100, -50, 'rmoveto', 2, 'callsubr',
        0, -50, 'rmoveto', 2, 'callsubr', 50, 100, 300, 0, 'callsubr', 'closepath', 'endchar'])

    name = 'Pragmatic Type1 Test Sans'
    head = font['head']
    program = T1Font.__new__(T1Font)
    program.encoding = 'ascii'
    program.font = {
        'FontInfo': {'version': '001.000', 'FullName': name, 'FamilyName': name, 'Weight': 'Book', 'ItalicAngle': 0, 'isFixedPitch': False},
        'FontName': 'PragmaticType1TestSans',
        'Encoding': StandardEncoding,
        'PaintType': 0,
        'FontType': 1,
        'FontMatrix': [0.001, 0, 0, 0.001, 0, 0],
        'FontBBox': [round(v * scale) for v in (head.xMin, head.yMin, head.xMax, head.yMax)],
        'Private': {'RD': RD_value, 'ND': ND_values[0], 'NP': PD_values[0], 'Subrs': [T1CharString(bytecode=b) for b in std_subrs],
                    'BlueValues': [], 'MinFeature': [16, 16], 'password': 5839, 'lenIV': 4},
        'CharStrings': charstrings,
    }
    (FONTS / 'PragmaticType1TestSans.t1').write_bytes(program.createData())
    entries = read_manifest(FONTS)
    entries['PragmaticType1TestSans.t1'] = {
        'origin': f'{origin}, DejaVuSans.ttf', 'licence': licence + ', renamed as it requires of a modified font',
        'producedBy': f'scripts/visual-references.py pdf-fonts, fontTools {fontTools.version}: DejaVu Sans subset to U+0020-007E and '
                      'U+00A0-00FF, each glyph scaled by 1000/unitsPerEm and drawn into a Type 1 charstring by a BasePen, Aacute '
                      'replaced by a seac of A and acute and hyphen by a bar topped by a flex, written by t1Lib.T1Font.createData '
                      f'as a Type 1 program named "{name}" with StandardEncoding, lenIV 4 and the standard Subrs 0-3',
        'date': TODAY,
    }

    seac_name = 'Pragmatic CFF Seac Test Sans'
    order = ['.notdef', 'space', 'A', 'H', 'acute', 'Aacute']
    cff_charstrings = {}
    for glyph in order:
        if glyph == 'Aacute':
            cff_charstrings[glyph] = T2CharString(program=[width(glyph), accent_x, accent_y, 65, 194, 'endchar'])
            continue
        pen = T2CharStringPen(width(glyph), glyphs)
        glyphs[glyph].draw(TransformPen(pen, (scale, 0, 0, scale, 0, 0)))
        cff_charstrings[glyph] = pen.getCharString()
    builder = FontBuilder(1000, isTTF=False)
    builder.setupGlyphOrder(order)
    builder.setupCharacterMap({0x20: 'space', 0x41: 'A', 0x48: 'H', 0xB4: 'acute', 0xC1: 'Aacute'})
    builder.setupCFF('PragmaticCffSeacTestSans', {'FullName': seac_name, 'FamilyName': seac_name, 'Weight': 'Book'}, cff_charstrings, {})
    builder.setupHorizontalMetrics({glyph: (width(glyph), 0) for glyph in order})
    builder.setupHorizontalHeader(ascent=928, descent=-236)
    builder.setupNameTable({'familyName': seac_name, 'styleName': 'Regular'})
    builder.setupOS2(sTypoAscender=760, sTypoDescender=-240, usWinAscent=928, usWinDescent=236)
    builder.setupPost()
    builder.save(str(FONTS / 'PragmaticCffSeacTestSans.otf'))
    entries['PragmaticCffSeacTestSans.otf'] = {
        'origin': f'{origin}, DejaVuSans.ttf', 'licence': licence + ', renamed as it requires of a modified font',
        'producedBy': f'scripts/visual-references.py pdf-fonts, fontTools {fontTools.version}: space, A, H and acute of DejaVu Sans '
                      'scaled by 1000/unitsPerEm into T2CharStringPen, Aacute a Type 2 endchar seac of A and acute, built by '
                      f'fontBuilder.FontBuilder as an OpenType font with CFF outlines named "{seac_name}"',
        'date': TODAY,
    }
    write_manifest(FONTS, entries)


def format_files():
    """ICO and CUR, TGA, PBM/PGM/PPM and QOI files, for the managed decoders of #989. Pillow writes what it can write;
    what it cannot (the plain PNM kinds, 16-bit PPM, a maxval other than 255, 16-bit TGA, CUR) the script writes byte by
    byte from the specification. Beside each file, `<file>.png` is Pillow's reading of it as RGBA, which the decoder is
    held to pixel for pixel; a file deeper than 8 bits has `<file>.samples` instead, the samples the script wrote, scaled
    to 16 bits, little-endian."""
    import struct
    tools = f'Pillow {PIL.__version__}, NumPy {np.__version__}'
    coffee = data.coffee()[120:157, 200:261]  # 61 x 37: odd in both directions
    yy, xx = np.mgrid[0:coffee.shape[0], 0:coffee.shape[1]]
    ramp = np.clip(255 - np.hypot(yy - 18, xx - 30) * 6, 0, 255).astype(np.uint8)
    ramp[0, 0] = 0
    rgb = Image.fromarray(coffee)
    rgba = Image.fromarray(np.dstack([coffee, ramp]))
    grey = rgb.convert('L')
    # Flat stretches and repeated colours, for run-length packets and QOI's runs and index.
    flat = np.zeros((40, 70, 4), np.uint8)
    flat[..., 3] = 255
    flat[:, 10:30] = (200, 30, 30, 255)
    flat[5:20, 40:66] = (30, 200, 30, 128)
    flat[::7, ::5] = (10, 20, 250, 255)
    flat = Image.fromarray(flat)
    coffee_entry = ('coffee', f'scikit-image {skimage.__version__}, skimage.data.coffee, a 61 x 37 crop', SOURCES['coffee'][2])
    synthetic = ('synthetic', 'synthetic, made by the script', 'no licence needed: generated pixels')
    directories = {'ico': ICO, 'tga': TGA, 'pnm': PNM, 'qoi': QOI}
    entries = {kind: {} for kind in directories}
    for directory in directories.values():
        directory.mkdir(parents=True, exist_ok=True)
        for old in directory.iterdir():
            if old.name != 'references.json':
                old.unlink()

    def record(kind, file, source, how):
        _, origin, licence = source
        entries[kind][file] = {'origin': origin, 'licence': licence,
                               'producedBy': f'scripts/visual-references.py formats, {tools}: {how}', 'date': TODAY}

    def expect(kind, file):
        path = directories[kind] / file
        with Image.open(path) as image:
            image.convert('RGBA').save(path.with_name(file + '.png'))

    def pillow(kind, file, image, source, how, format, **options):
        image.save(directories[kind] / file, format, **options)
        settings = ', '.join(f'{key}={value!r}' for key, value in sorted(options.items()))
        record(kind, file, source, f'{how}, saved by Pillow as {format}' + (f' with {settings}' if settings else ''))
        expect(kind, file)

    def written(kind, file, content, source, how, samples=None, read=True):
        (directories[kind] / file).write_bytes(content)
        record(kind, file, source, how)
        if not read:
            return
        if samples is None:
            expect(kind, file)
        else:
            (directories[kind] / (file + '.samples')).write_bytes(np.asarray(samples, '<u2').tobytes())

    # QOI: Pillow's encoder, RGB and RGBA.
    pillow('qoi', 'coffee-rgb.qoi', rgb, coffee_entry, 'the crop', 'QOI', colorspace='sRGB')
    pillow('qoi', 'coffee-rgba.qoi', rgba, coffee_entry, 'the crop with a radial alpha ramp', 'QOI', colorspace='sRGB')
    pillow('qoi', 'flat-rgba.qoi', flat, synthetic, 'a 70 x 40 image of flat colours and a translucent block', 'QOI', colorspace='sRGB')

    # TGA: every image type Pillow writes, uncompressed and run-length, both origins; then 16-bit, by hand.
    palette = rgb.quantize(colors=200)
    for name, image, source, how in (('rgb', rgb, coffee_entry, 'the crop'),
                                     ('rgba', rgba, coffee_entry, 'the crop with a radial alpha ramp'),
                                     ('grey', grey, coffee_entry, 'the crop as luma'),
                                     ('palette', palette, coffee_entry, 'the crop quantized to 200 colours'),
                                     ('flat', flat, synthetic, 'a 70 x 40 image of flat colours and a translucent block')):
        pillow('tga', f'{name}.tga', image, source, how, 'TGA')
        pillow('tga', f'{name}-rle.tga', image, source, how, 'TGA', compression='tga_rle')
    pillow('tga', 'rgb-top.tga', rgb, coffee_entry, 'the crop', 'TGA', orientation=1)
    pillow('tga', 'rgba-rle-top.tga', rgba, coffee_entry, 'the crop with a radial alpha ramp', 'TGA', compression='tga_rle', orientation=1)
    five = (np.asarray(rgb).astype(np.uint16) >> 3)
    words = (five[..., 0] << 10) | (five[..., 1] << 5) | five[..., 2]
    words = words | ((ramp >= 128).astype(np.uint16) << 15)
    # Pillow reads every 16-bit TGA as RGBA with the attribute bit inverted, whatever the descriptor says. ImageMagick reads
    # the bit as alpha, 1 opaque, only when the descriptor gives one alpha bit, and image-rs never does. The expected
    # pixels take Pillow's colours and ImageMagick's alpha.
    for file, flags, how in (('rgb16-top.tga', 0x21, 'one alpha bit in the descriptor: the attribute bit is alpha, 1 opaque'),
                             ('rgb16-noalpha-top.tga', 0x20, 'no alpha bit in the descriptor: opaque, the attribute bit ignored')):
        header = struct.pack('<BBBHHBHHHHBB', 0, 0, 2, 0, 0, 0, 0, 0, 61, 37, 16, flags)
        written('tga', file, header + words.astype('<u2').tobytes(), coffee_entry,
                'the crop as 5-5-5 with the alpha ramp above half as the attribute bit, image type 2, 16 bits, top-left origin, '
                f'written by the script; {how}, as ImageMagick reads it; the colours as Pillow reads them', read=False)
        with Image.open(TGA / file) as image:
            expected = np.asarray(image.convert('RGBA')).copy()
        expected[..., 3] = (((words >> 15) & 1) * 255).astype(np.uint8) if flags & 0x0F else 255
        Image.fromarray(expected).save(TGA / (file + '.png'))

    # PNM: what Pillow writes (P4, P5, P6, P5 at 16 bits), then the plain kinds, a maxval of 15 and 16-bit PPM by hand.
    pillow('pnm', 'bits.pbm', grey.point(lambda v: 255 if v > 110 else 0).convert('1', dither=Image.Dither.NONE),
           coffee_entry, 'the crop thresholded at 110', 'PPM')
    pillow('pnm', 'grey.pgm', grey, coffee_entry, 'the crop as luma', 'PPM')
    pillow('pnm', 'rgb.ppm', rgb, coffee_entry, 'the crop', 'PPM')
    deep = (np.asarray(grey).astype(np.uint32) * 257 + xx * 3).astype(np.uint16)
    written('pnm', 'grey16.pgm', b'P5\n61 37\n65535\n' + deep.astype('>u2').tobytes(), coffee_entry,
            'the crop as luma at 16 bits plus three steps a column, binary PGM, written by the script', samples=deep)
    deep_rgb = (np.asarray(rgb).astype(np.uint32) * 257 + yy[..., None] * 5).astype(np.uint16)
    written('pnm', 'rgb16.ppm', b'P6 61 37 65535 ' + deep_rgb.astype('>u2').tobytes(), coffee_entry,
            'the crop at 16 bits plus five steps a row, binary PPM, one line of header, written by the script', samples=deep_rgb)
    tenbit = (np.asarray(grey).astype(np.uint32) * 1023 // 255).astype(np.uint16)
    written('pnm', 'grey-maxval-1023.pgm', b'P5\n# a comment in the header\n61 37\n1023\n' + tenbit.astype('>u2').tobytes(),
            coffee_entry, 'the crop as luma on a maxval of 1023, binary PGM with a comment, written by the script',
            samples=(tenbit.astype(np.float64) * 65535 / 1023 + 0.5).astype(np.uint16))
    small = np.asarray(rgb)[:9, :11]
    bits = (np.asarray(grey)[:9, :11] <= 110).astype(np.uint8)
    lines = '\n'.join(' '.join(str(v) for v in row) for row in bits)
    written('pnm', 'plain.pbm', f'P1\n# plain\n11 9\n{lines}\n'.encode(), coffee_entry,
            'an 11 x 9 corner of the crop thresholded at 110 (1 is black), plain PBM, written by the script')
    fifteen = np.asarray(grey)[:9, :11] // 17
    lines = '\n'.join(' '.join(str(v) for v in row) for row in fifteen)
    written('pnm', 'plain-maxval-15.pgm', f'P2\n11 9\n15\n{lines}\n'.encode(), coffee_entry,
            'an 11 x 9 corner of the crop as luma on a maxval of 15, plain PGM, written by the script')
    lines = '\n'.join(' '.join(str(v) for v in row.ravel()) for row in small)
    written('pnm', 'plain.ppm', f'P3\n11 9\n255\n{lines}\n'.encode(), coffee_entry,
            'an 11 x 9 corner of the crop, plain PPM, written by the script')

    # ICO: PNG entries and BMP entries at several sizes, the largest being the image; a palette icon; a cursor.
    icon = rgba.resize((48, 48), Image.Resampling.LANCZOS)
    pillow('ico', 'png-entries.ico', icon, coffee_entry, 'the crop with its alpha ramp resized to 48 x 48 by Lanczos',
           'ICO', sizes=[(16, 16), (32, 32), (48, 48)])
    pillow('ico', 'bmp-entries.ico', icon, coffee_entry, 'the crop with its alpha ramp resized to 48 x 48 by Lanczos',
           'ICO', sizes=[(16, 16), (32, 32), (48, 48)], bitmap_format='bmp')
    big = rgba.resize((256, 256), Image.Resampling.LANCZOS)
    pillow('ico', 'large.ico', big, coffee_entry, 'the crop with its alpha ramp resized to 256 x 256 by Lanczos', 'ICO',
           sizes=[(32, 32), (256, 256)])
    cursor = bytearray((ICO / 'bmp-entries.ico').read_bytes())
    cursor[2] = 2
    count = struct.unpack_from('<H', cursor, 4)[0]
    for entry in range(count):
        struct.pack_into('<HH', cursor, 6 + entry * 16 + 4, 3, 5)
    # Pillow reads a cursor through its BMP plugin, which drops a 32-bit entry's alpha: the cursor is held to the
    # reading of the icon it was made from, whose pixels it carries unchanged.
    written('ico', 'bmp-entries.cur', bytes(cursor), coffee_entry,
            'bmp-entries.ico with its type set to a cursor and each entry given a hotspot of (3, 5), written by the script; '
            'its pixels are those of bmp-entries.ico.png', read=False)
    # Fewer bits than 32: a palette and the AND mask, which alone says what is transparent. Written by the script, because
    # Pillow writes such a mask unpadded, six bytes a row of 48 pixels where the format pads to eight, and reads the eight.
    quantized = icon.convert('RGB').quantize(colors=16)
    indices = np.asarray(quantized)
    colours = np.asarray(quantized.getpalette()[:48], np.uint8).reshape(16, 3)
    transparent = (np.asarray(icon)[..., 3] < 128).astype(np.uint8)
    mask_rows = np.packbits(np.pad(transparent, ((0, 0), (0, 16))), axis=1)[::-1]
    for file, bits in (('palette8-bmp.ico', 8), ('palette4-bmp.ico', 4)):
        pixels = indices if bits == 8 else (indices[:, 0::2] << 4) | indices[:, 1::2]
        dib = (struct.pack('<IiiHHIIiiII', 40, 48, 96, 1, bits, 0, 0, 0, 0, 16, 0)
               + np.hstack([colours[:, ::-1], np.zeros((16, 1), np.uint8)]).tobytes()
               + np.ascontiguousarray(pixels[::-1]).astype(np.uint8).tobytes() + mask_rows.tobytes())
        directory = struct.pack('<HHH', 0, 1, 1) + struct.pack('<BBBBHHII', 48, 48, 16, 0, 1, bits, len(dib), 22)
        written('ico', file, directory + dib, coffee_entry,
                f'the 48 x 48 icon quantized to 16 colours, a {bits}-bit bitmap with an AND mask that is 1 where the alpha is '
                'below 128, rows padded to four bytes, written by the script')

    for kind, directory in directories.items():
        write_manifest(directory, entries[kind])


def animations():
    """Animated GIFs, WebPs and APNGs Pillow wrote, for the managed decoders' frames (#989): each disposal, offsets from Pillow's own
    optimisation of the frames, delays that differ from frame to frame, and a loop count, none or forever. Beside each
    file, `<file>.<n>.png` is frame n as Pillow composes it on the canvas, as RGBA, and `<file>.timing.json` the frame
    count, each frame's delay in milliseconds and the loop count (null when the file has none, which plays once).

    Pillow restores a frame disposed to the background to transparent only when the frame has a transparent colour, and
    to the opaque background colour otherwise, where browsers restore transparent either way: every file here that
    disposes to the background has a transparent colour, so the two agree."""
    import json
    ANIMATION.mkdir(parents=True, exist_ok=True)
    for old in ANIMATION.iterdir():
        if old.name != 'references.json':
            old.unlink()
    coffee = data.coffee()
    synthetic = ('synthetic', 'synthetic, made by the script', 'no licence needed: generated pixels')
    coffee_source = ('coffee', f'scikit-image {skimage.__version__}, skimage.data.coffee, 48 x 32 crops', SOURCES['coffee'][2])
    entries = {}
    yy, xx = np.mgrid[0:32, 0:48]

    def save(file, frames, source, how, **options):
        kind = {'.gif': 'GIF', '.webp': 'WEBP', '.apng': 'PNG'}[Path(file).suffix]
        frames[0].save(ANIMATION / file, kind, save_all=True, append_images=frames[1:], **options)
        settings = ', '.join(f'{key}={value!r}' for key, value in sorted(options.items()))
        _, origin, licence = source
        entries[file] = {'origin': origin, 'licence': licence,
                         'producedBy': f'scripts/visual-references.py animations, {TOOLS}: {how}, saved by Pillow with save_all=True, '
                                       f'{settings}', 'date': TODAY}
        delays = []
        # Pillow shows an APNG's default image, which is not part of the animation, as its frame 0: the expected
        # frames start after it.
        first = 1 if options.get('default_image') else 0
        with Image.open(ANIMATION / file) as image:
            loop = image.info.get('loop')
            for n in range(first, image.n_frames):
                image.seek(n)
                # A WebP frame's duration is set when the frame is loaded, which the conversion does.
                rgba = image.convert('RGBA')
                delays.append(round(image.info.get('duration', 0)))
                rgba.save(ANIMATION / f'{file}.{n - first}.png')
        (ANIMATION / f'{file}.timing.json').write_text(
            json.dumps({'frames': len(delays), 'delays': delays, 'loop': loop}, indent=2) + '\n', encoding='utf-8')

    # Opaque, a window panning across the photograph: each frame differs everywhere, delays differ, loop forever.
    panning = [Image.fromarray(coffee[100 + 6 * k:132 + 6 * k, 180 + 9 * k:228 + 9 * k]) for k in range(5)]
    save('panning-forever.gif', panning, coffee_source, 'five 48 x 32 crops of the photograph, panning', duration=[100, 40, 250, 30, 70],
         loop=0)

    # A disc moving over transparency, each frame disposed to the background: the disc is gone before the next is drawn.
    def disc(cx, colour):
        frame = np.zeros((32, 48, 4), np.uint8)
        inside = np.hypot(yy - 16, xx - cx) <= 7
        frame[inside] = colour
        return Image.fromarray(frame)
    sprites = [disc(8 + 10 * k, (220, 40 + 40 * k, 30, 255)) for k in range(4)]
    save('sprite-background.gif', sprites, synthetic, 'a disc of radius 7 moving right over transparency, a different red in each frame',
         duration=[60, 80, 60, 120], loop=3, disposal=2)

    # An opaque photograph kept (disposal 1), then squares drawn over it and each restored (disposal 3) before the next.
    def square(left, colour):
        frame = np.zeros((32, 48, 4), np.uint8)
        frame[8:20, left:left + 12] = colour
        return Image.fromarray(frame)
    backdrop = Image.fromarray(np.dstack([coffee[200:232, 300:348], np.full((32, 48), 255, np.uint8)]))
    overlays = [backdrop] + [square(4 + 14 * k, (30, 30 + 90 * k, 230, 255)) for k in range(3)]
    save('overlay-previous.gif', overlays, coffee_source, 'a 48 x 32 crop of the photograph, then three squares over it, each restored '
         'to the photograph after it is shown', duration=[200, 100, 100, 100], loop=0, disposal=[1, 3, 3, 3])

    # Three flat frames and no loop extension: played once.
    flats = [Image.fromarray(np.full((32, 48, 3), colour, np.uint8)) for colour in ((250, 0, 0), (0, 250, 0), (0, 0, 250))]
    save('flat-once.gif', flats, synthetic, 'three frames of one colour each, no loop count', duration=[500, 500, 1000])

    # What Pillow does not write, assembled by the script: a frame smaller than the canvas disposed to the background with
    # no transparent colour, which browsers restore to transparent and Pillow to the background colour; an interlaced
    # frame; a first frame disposed to the previous canvas, which is the empty one. Each frame's LZW data is Pillow's, from
    # a single-frame GIF of that frame alone; the expected frames are the script's, by the browsers' rules.
    import io
    import struct

    def lzw_of(pixels, interlace):
        buffer = io.BytesIO()
        Image.fromarray(pixels).quantize(colors=16, dither=Image.Dither.NONE).save(buffer, 'GIF', interlace=interlace)
        gif = buffer.getvalue()
        flags = gif[10]
        palette = gif[13:13 + (3 << ((flags & 7) + 1))] if flags & 0x80 else b''
        p = 13 + len(palette)
        while gif[p] == 0x21:
            p += 2
            while gif[p]:
                p += 1 + gif[p]
            p += 1
        descriptor = gif[p + 1:p + 10]
        p += 10
        if descriptor[8] & 0x80:
            palette = gif[p:p + (3 << ((descriptor[8] & 7) + 1))]
            p += len(palette)
        start = p
        p += 1
        while gif[p]:
            p += 1 + gif[p]
        with Image.open(io.BytesIO(gif)) as single:
            quantized = np.asarray(single.convert('RGB'))
        return palette, gif[start:p + 1], bool(descriptor[8] & 0x40), quantized

    # A frame's blocks, and its pixels as quantized: what the frame draws.
    def frame_block(left, top, pixels, disposal, delay_cs, interlace=False):
        palette, lzw, interlaced, quantized = lzw_of(pixels, interlace)
        assert interlaced == interlace
        size = len(palette) // 3
        bits = max(size.bit_length() - 2, 0)
        control = bytes([0x21, 0xF9, 4, disposal << 2]) + struct.pack('<H', delay_cs) + bytes([0, 0])
        descriptor = bytes([0x2C]) + struct.pack('<HHHH', left, top, pixels.shape[1], pixels.shape[0]) + bytes(
            [0x80 | (0x40 if interlace else 0) | bits])
        return control + descriptor + palette + lzw, quantized

    canvas_w, canvas_h = 32, 20
    blue = np.zeros((canvas_h, canvas_w, 3), np.uint8)
    blue[...] = (20, 40, 200)
    blue[:, ::3] = (20, 200, 40)
    red = np.zeros((7, 9, 3), np.uint8)
    red[...] = (210, 30, 30)
    red[::2] = (250, 220, 10)
    stripes = np.zeros((18, 16, 3), np.uint8)
    stripes[...] = ((np.arange(18) * 13) % 256)[:, None, None]
    first, blue = frame_block(0, 0, blue, 3, 10)
    second, _ = frame_block(0, 0, blue, 1, 20)
    third, red = frame_block(5, 4, red, 2, 30)
    fourth, stripes = frame_block(14, 1, stripes, 0, 40, interlace=True)
    gif = (b'GIF89a' + struct.pack('<HH', canvas_w, canvas_h) + bytes([0, 0, 0]) + first + second + third + fourth + b'\x3b')
    (ANIMATION / 'assembled.gif').write_bytes(gif)
    entries['assembled.gif'] = {
        'origin': synthetic[1], 'licence': synthetic[2],
        'producedBy': f'scripts/visual-references.py animations, {TOOLS}: a 32 x 20 canvas with no global table and no loop '
                      'count; a full frame disposed to the previous (empty) canvas, the same frame kept, a 9 x 7 frame at 5,4 '
                      'with no transparent colour disposed to the background, and an interlaced 16 x 18 frame at 14,1; each '
                      "frame's palette and LZW data from Pillow's single-frame GIF of it, the file assembled by the script; the "
                      "expected frames by the script, by the browsers' rules", 'date': TODAY}

    def rgba(pixels):
        return np.dstack([pixels, np.full(pixels.shape[:2], 255, np.uint8)])
    canvas = np.zeros((canvas_h, canvas_w, 4), np.uint8)
    shown = []
    canvas[:, :] = rgba(blue)
    shown.append(canvas.copy())
    canvas[:, :] = 0  # disposed to the previous canvas: the empty one
    canvas[:, :] = rgba(blue)
    shown.append(canvas.copy())
    canvas[4:11, 5:14] = rgba(red)
    shown.append(canvas.copy())
    canvas[4:11, 5:14] = 0  # disposed to the background: transparent
    canvas[1:19, 14:30] = rgba(stripes)
    shown.append(canvas.copy())
    for n, frame in enumerate(shown):
        Image.fromarray(frame).save(ANIMATION / f'assembled.gif.{n}.png')
    (ANIMATION / 'assembled.gif.timing.json').write_text(
        json.dumps({'frames': 4, 'delays': [100, 200, 300, 400], 'loop': None}, indent=2) + '\n', encoding='utf-8')

    # Animated WebP, written by libwebp's animation encoder through Pillow, which cuts each frame to the rectangle that
    # changed and chooses its blending and disposal; read back through libwebp's animation decoder, whose frames are the
    # expected ones. The translucent squares make the blend of straight alpha matter.
    save('panning-lossless.webp', panning, coffee_source, 'the five panning crops, lossless', duration=[100, 40, 250, 30, 70], loop=0,
         lossless=True)
    save('sprite-lossy.webp', sprites, synthetic, 'the disc moving over transparency, lossy with an alpha plane',
         duration=[60, 80, 60, 120], loop=2, lossless=False, quality=70)

    def translucent(left, colour):
        frame = np.zeros((32, 48, 4), np.uint8)
        frame[6:22, left:left + 14] = colour
        return Image.fromarray(frame)
    glazes = [backdrop] + [translucent(3 + 15 * k, (240, 30 + 100 * k, 40, 90 + 60 * k)) for k in range(3)]
    save('glaze-mixed.webp', glazes, coffee_source, 'the 48 x 32 crop of the photograph, then three translucent squares over it, each '
         'frame whole', duration=[200, 100, 100, 100], loop=0, lossless=True, allow_mixed=True, minimize_size=True)

    # What libwebp's encoder does not write from whole frames: a translucent frame blended over what is already there.
    # Each frame's VP8L data is Pillow's, from a lossless still image of that frame alone; the file is assembled by the
    # script; the expected frames are libwebp's reading of it, through Pillow.
    def vp8l_of(rgba):
        buffer = io.BytesIO()
        Image.fromarray(rgba).save(buffer, 'WEBP', lossless=True, exact=True)
        still = buffer.getvalue()
        assert still[12:16] == b'VP8L', 'a lossless still image is a simple VP8L file'
        return still[20:20 + struct.unpack_from('<I', still, 16)[0]]

    def riff_chunk(tag, payload):
        return tag + struct.pack('<I', len(payload)) + payload + (bytes(1) if len(payload) & 1 else b'')

    def anmf(x, y, rgba, duration, blend, dispose):
        height, width = rgba.shape[:2]
        header = (bytes([x // 2 & 255, x // 2 >> 8 & 255, 0, y // 2 & 255, y // 2 >> 8 & 255, 0])
                  + (width - 1).to_bytes(3, 'little') + (height - 1).to_bytes(3, 'little') + duration.to_bytes(3, 'little')
                  + bytes([(0 if blend else 2) | (1 if dispose else 0)]))
        return riff_chunk(b'ANMF', header + riff_chunk(b'VP8L', vp8l_of(rgba)))

    ground = np.zeros((20, 30, 4), np.uint8)
    ground[...] = (30, 90, 200, 255)
    ground[:, :10, 3] = 140
    ground[:, 20:, 3] = 0
    veil = np.zeros((12, 22, 4), np.uint8)
    veil[...] = (250, 200, 20, 0)
    veil[:, :, 3] = np.linspace(20, 235, 22, dtype=np.uint8)[None, :]
    veil[4:8, :, 3] = 255
    body = (riff_chunk(b'VP8X', bytes([0x12, 0, 0, 0]) + (30 - 1).to_bytes(3, 'little') + (20 - 1).to_bytes(3, 'little'))
            + riff_chunk(b'ANIM', bytes([0, 0, 0, 0]) + (4).to_bytes(2, 'little'))
            + anmf(0, 0, ground, 150, True, False) + anmf(4, 4, veil, 250, True, True) + anmf(6, 2, veil[:8, :14], 350, True, False))
    (ANIMATION / 'blend-assembled.webp').write_bytes(b'RIFF' + struct.pack('<I', 4 + len(body)) + b'WEBP' + body)
    entries['blend-assembled.webp'] = {
        'origin': synthetic[1], 'licence': synthetic[2],
        'producedBy': f'scripts/visual-references.py animations, {TOOLS}: a 30 x 20 canvas played 4 times; a ground opaque, '
                      'translucent and transparent in thirds and marked to blend over the empty canvas (a key frame libwebp copies), then a veil of alpha rising from 20 to 235 blended over it at 4,4 '
                      "and disposed to the background, then a crop of the veil blended at 6,2; each frame's VP8L data from "
                      "Pillow's lossless still image of it, the file assembled by the script; the expected frames libwebp's "
                      'reading through Pillow', 'date': TODAY}
    with Image.open(ANIMATION / 'blend-assembled.webp') as image:
        delays = []
        for n in range(image.n_frames):
            image.seek(n)
            rgba = image.convert('RGBA')
            delays.append(round(image.info.get('duration', 0)))
            rgba.save(ANIMATION / f'blend-assembled.webp.{n}.png')
        (ANIMATION / 'blend-assembled.webp.timing.json').write_text(
            json.dumps({'frames': len(delays), 'delays': delays, 'loop': image.info.get('loop')}, indent=2) + '\n', encoding='utf-8')

    # APNG, written by Pillow, which also cuts each frame to the rectangle that changed. Its reader blends a frame over
    # the canvas by pasting through the frame's alpha, which is the APNG "over" only where the alpha is 0 or 255: every
    # frame here that blends is opaque or fully transparent, pixel by pixel.
    save('panning.apng', panning, coffee_source, 'the five panning crops', duration=[100, 40, 250, 30, 70], loop=0)
    save('sprite-background.apng', sprites, synthetic, 'the disc moving over transparency, each frame disposed to the background',
         duration=[60, 80, 60, 120], loop=3, disposal=1, blend=0)
    # Pillow's reader keeps the canvas after a frame blended over as the "previous" one too (it pastes into _prev_im and
    # makes it the image), so a frame disposed to the previous canvas after one that blends is restored wrongly: the
    # file disposed to the previous canvas replaces, and the one that blends over keeps.
    save('overlay-previous.apng', overlays, coffee_source, 'the photograph, then three opaque squares on transparency, each '
         'replacing its rectangle and restored to the photograph after it is shown', duration=[200, 100, 100, 100], loop=0,
         disposal=[0, 2, 2, 2], blend=0)
    save('overlay-over.apng', overlays, coffee_source, 'the photograph, then three opaque squares blended over it and kept',
         duration=[200, 100, 100, 100], loop=0, disposal=0, blend=[0, 1, 1, 1])
    save('default-image.apng', flats, synthetic, 'three frames of one colour each, the first the default image outside the animation',
         duration=[500, 1000], loop=1, default_image=True)

    write_manifest(ANIMATION, entries)


RESVG_SUITE_COMMIT = 'd8e064337faf01bc5a9579187a56dbdbe3eacc72'
RESVG_SUITE = f'https://codeload.github.com/linebender/resvg-test-suite/tar.gz/{RESVG_SUITE_COMMIT}'
# GitHub generates the archive; should the bytes ever change, check the files against the commit before taking a new hash.
RESVG_SUITE_SHA256 = 'ab3825d42d8f7a19d89d100a0058e589358ddf7ccef769e456e0b67cdeb4a11a'
RESVG_LICENCE = 'MIT, LICENSE-resvg-test-suite beside the files: "Copyright (c) 2018 Reizner Evgeniy"'
SVG_CATEGORIES = ('shapes', 'structure', 'painting', 'paint-servers', 'masking', 'text', 'filters')
# What the renderer does not draw yet, found in a test's markup (its title, description and comments left out): a test
# that uses any of it is not copied, whatever it scores, so none passes because the part it checks is small.
SVG_FEATURES = [
    (r'<marker|marker-(start|mid|end)|marker\s*[=:]', 'markers'),
    (r'(?<![-\w])clip\s*[=:]\s*["\']?\s*rect\(', 'the clip property, which SVG 2 deprecates'),
    (r'<image[^>]*[\s:]href\s*=\s*["\']\s*(?!data:)', 'an image in another file or at a URL, which the renderer never reads'),
    (r'<textPath', 'text on a path'),
    (r'<tref', 'tref, which SVG 2 removed'),
    (r'text-decoration', 'text decoration'),
    (r'writing-mode|glyph-orientation', 'vertical text'),
    (r'baseline-shift|dominant-baseline|alignment-baseline', 'baselines other than the alphabetic one'),
    (r'textLength|lengthAdjust', 'textLength'),
    (r'font-variant|font-stretch|font-size-adjust', 'font variants, stretches and size adjustment'),
    (r'font-style\s*[=:]\s*["\']?\s*(italic|oblique)', 'italic and oblique text, whose font the package does not carry'),
    (r'(?<![-\w])font\s*[=:]', 'the font shorthand'),
    (r'(?<![-\w])kerning\s*[=:]', "SVG 1.1's kerning property"),
    (r'(?<![-\w])direction\s*[=:]|unicode-bidi', 'right-to-left and bidirectional text'),
    # Only where there is text: a font family elsewhere, such as one that sizes an ic unit, draws nothing in it.
    (r'(?s)(?=.*<text)(?=.*font-family\s*[=:]\s*(?!["\']?\s*Noto Sans\s*(["\';]|$)))',
     'a font family other than Noto Sans, the one the package carries'),
    (r'[\u0590-\u08FF\u0900-\u0DFF\u0E00-\u0FFF\u1100-\u11FF\u2E80-\u9FFF\uAC00-\uD7AF\uF900-\uFAFF\uFE70-\uFEFF\U0001F000-\U0001FAFF]',
     'a script or emoji that needs shaping, or a font other than Noto Sans'),
    (r'[\u0300-\u036F]', 'combining marks, which need shaping'),
    (r'<pattern', 'patterns'),
    (r'clip-path\s*[=:]\s*["\']?\s*(circle|ellipse|inset|polygon|path)\(', 'a CSS shape as a clip path'),
    (r'<fe(?!GaussianBlur\b)', 'filter primitives other than feGaussianBlur'),
    (r'filter\s*[=:]\s*["\']?[^;"\'>]*\b(blur|brightness|contrast|drop-shadow|grayscale|hue-rotate|invert|opacity|saturate|sepia)\(',
     'CSS filter functions'),
    (r'BackgroundImage|BackgroundAlpha|FillPaint|StrokePaint|enable-background',
     'filter inputs other than the source graphic, its alpha and earlier results'),
    (r'<feGaussianBlur[^>]*\s(x|y|width|height)\s*=', "a filter primitive's subregion"),
    (r'<filter[^>]*href', 'a filter that takes its attributes or primitives from another'),
    (r'mix-blend-mode|isolation', 'blend modes'),
    (r'context-(fill|stroke)', 'context paint'),
    (r'paint-order', 'paint-order'),
    (r'image-rendering', 'image-rendering'),
]
SVG_EXCLUDED = {
    'shapes/rect/ch-values.svg': 'ch is the advance of a glyph, which needs the font',
    'shapes/rect/vw-and-vh-values.svg': 'viewport units are of the page a file is shown in, which a file drawn alone does not have',
    'shapes/rect/vmin-and-vmax-values.svg': 'viewport units are of the page a file is shown in, which a file drawn alone does not have',
    'structure/svg/no-size.svg': 'no width, height or viewBox: the size comes from the page, and the reference assumes 200 x 200',
    'structure/style/external-CSS.svg': 'it imports another file, which the renderer never reads',
    'structure/use/xlink-to-an-external-file.svg': 'it refers to another file, which the renderer never reads',
    'structure/svg/not-UTF-8-encoding.svg': 'the reference draws its Cyrillic in a font other than Noto Sans; the encoding itself is tested in C#',
    'structure/image/embedded-svg-with-text.svg': 'the reference draws no text inside an embedded SVG file; this renderer draws it, as a browser does',
    'filters/feGaussianBlur/complex-transform.svg': "a blur on a turned element: along the image's axes here, along the element's in the reference",
    'filters/filter/transform-on-shape-with-filter-region.svg': "a filter on a skewed element: its region and blur along the image's axes here, along the element's in the reference",
    'filters/filter/on-a-thin-rect.svg': 'a filter region a few pixels wide: the reference blurs past it, by a rule not found',
    'filters/feGaussianBlur/huge-stdDeviation.svg': 'a deviation many times the filter region: the reference narrows it, by a rule no specification states',
    'text/font-size/named-value.svg': "the reference's medium is 12 user units; CSS's, and this renderer's, is 16",
    'text/font-size/named-value-without-a-parent.svg': "the reference's medium is 12 user units; CSS's, and this renderer's, is 16",
    'text/font-size/percent-value-without-a-parent.svg': "the reference's medium is 12 user units; CSS's, and this renderer's, is 16",
    'text/font-size/em-on-the-root-element.svg': "the reference's medium is 12 user units; CSS's, and this renderer's, is 16",
    'text/font-size/ex-on-the-root-element.svg': "the reference's medium is 12 user units; CSS's, and this renderer's, is 16",
}


def svg_files():
    """The static tests of resvg's test suite, each an SVG file and the PNG its renderer is held to, at a fixed commit;
    the tarball is checked against its SHA-256 first. A test is left out when it uses a feature the renderer does not
    draw, when its title marks the behaviour undefined (UB), or when SVG_EXCLUDED names it; the reasons are printed."""
    import hashlib
    import io
    import re
    import tarfile
    from collections import Counter
    with urllib.request.urlopen(RESVG_SUITE) as response:
        tarball = response.read()
    if hashlib.sha256(tarball).hexdigest() != RESVG_SUITE_SHA256:
        raise SystemExit(f'{RESVG_SUITE}: the SHA-256 is not the one recorded')
    if SVG.exists():
        shutil.rmtree(SVG)
    SVG.mkdir(parents=True)
    entries = {}
    left_out = Counter()
    prefix = f'resvg-test-suite-{RESVG_SUITE_COMMIT}/'
    with tarfile.open(fileobj=io.BytesIO(tarball), mode='r:gz') as archive:
        names = sorted(m.name[len(prefix):] for m in archive.getmembers() if m.isfile())
        tests = [n[len('tests/'):] for n in names
                 if n.startswith('tests/') and n.endswith('.svg') and n.split('/')[1] in SVG_CATEGORIES]
        for test in tests:
            svg = archive.extractfile(prefix + 'tests/' + test).read()
            text = svg.decode('utf-8', errors='replace')
            title = re.search(r'<title>(.*?)</title>', text, re.S)
            markup = re.sub(r'<title>.*?</title>|<desc>.*?</desc>|<!--.*?-->', '', text, flags=re.S)
            reason = SVG_EXCLUDED.get(test) or next((r for p, r in SVG_FEATURES if re.search(p, markup)), None)
            if reason is None and re.search(r'<text', markup) and not re.search(r'font-family', markup):
                reason = 'text in the reference renderer\'s default font, which is not the one the package carries'
            if reason is None and title and '(UB)' in title.group(1):
                reason = 'undefined behaviour, the reference one renderer\'s choice'
            if reason is not None:
                left_out[reason] += 1
                continue
            name = test.replace('/', '.')
            png = test[:-4] + '.png'
            (SVG / name).write_bytes(svg)
            (SVG / (name[:-4] + '.png')).write_bytes(archive.extractfile(prefix + 'tests/' + png).read())
            origin = f'resvg-test-suite at commit {RESVG_SUITE_COMMIT}, tests/{{}} ({RESVG_SUITE})'
            entries[name] = {'origin': origin.format(test), 'licence': RESVG_LICENCE,
                             'producedBy': 'scripts/visual-references.py svg: copied byte for byte', 'date': TODAY}
            entries[name[:-4] + '.png'] = {
                'origin': origin.format(png), 'licence': RESVG_LICENCE,
                'producedBy': 'scripts/visual-references.py svg: copied byte for byte, the image the suite holds renderers to',
                'date': TODAY}
        (SVG / 'LICENSE-resvg-test-suite').write_bytes(archive.extractfile(prefix + 'LICENSE').read())
        entries['LICENSE-resvg-test-suite'] = {
            'origin': f'resvg-test-suite at commit {RESVG_SUITE_COMMIT}, LICENSE ({RESVG_SUITE})', 'licence': RESVG_LICENCE,
            'producedBy': 'scripts/visual-references.py svg: copied byte for byte, the notice the MIT licence asks copies to carry',
            'date': TODAY}
    write_manifest(SVG, entries)
    print(f'{len(tests) - sum(left_out.values())} of {len(tests)} tests copied; left out:')
    for reason, count in left_out.most_common():
        print(f'  {count:4}  {reason}')


MUPDF = ROOT / 'Pragmatic.Documents' / 'tests' / 'Pragmatic.Documents.Pdf.Tests' / 'References' / 'MuPdf'
MUPDF_IMAGE = 'python:3.12-slim'
MUPDF_PACKAGE = 'pymupdf==2.3'
MUPDF_DPI = 96
MUPDF_DRAW = '''
import json
from pathlib import Path

import pymupdf

work = Path('/work')
pages = {}
for pdf in sorted(work.glob('*.pdf')):
    document = pymupdf.open(pdf)
    pages[pdf.name] = document.page_count
    for number, page in enumerate(document, start=1):
        page.get_pixmap(dpi=DPI, alpha=False, annots=False).save(work / f'{pdf.stem}-page-{number}.png')
(work / 'drawn.json').write_text(json.dumps({'pages': pages, 'pymupdf': pymupdf.__version__, 'mupdf': pymupdf.mupdf_version}))
'''


def mupdf_pages():
    """The reference set of Pragmatic.Documents.Pdf.Tests rendered to PDF, and every page of it drawn by MuPDF, through
    PyMuPDF in a container (Docker on the path): what Pragmatic.Pdf's rasterizer is held to (#994).

    The PDFs come from Pragmatic code, the managed document renderer, which is not the code they check: the test that
    writes them (TheReferenceSetIsWrittenTheSameEveryTimeTests) asserts the renderer writes the same bytes twice, and writes
    them with the digest of the document each comes from. Both the PDFs and MuPDF's drawings are committed: the drawings
    are of those bytes, and a later change to the document renderer leaves them as they are."""
    import hashlib
    import os
    import subprocess
    import tempfile
    tests = ROOT / 'Pragmatic.Documents' / 'tests' / 'Pragmatic.Documents.Pdf.Tests' / 'Pragmatic.Documents.Pdf.Tests.csproj'
    with tempfile.TemporaryDirectory() as work:
        work = Path(work)
        subprocess.run(['dotnet', 'test', str(tests), '-f', 'net10.0',
                        '--filter', 'FullyQualifiedName~TheReferenceSetIsWrittenTheSameEveryTimeTests'],
                       env={**os.environ, 'PRAGMATIC_MUPDF_INPUTS_TO': str(work)}, check=True)
        digests = json.loads((work / 'digests.json').read_text(encoding='utf-8'))
        if not digests:
            raise SystemExit('the test wrote no PDF')
        (work / 'draw.py').write_text(MUPDF_DRAW.replace('DPI', str(MUPDF_DPI)), encoding='ascii', newline='\n')
        subprocess.run(['docker', 'run', '--rm', '-v', f'{work}:/work', MUPDF_IMAGE, 'sh', '-c',
                        f'pip install -q --root-user-action=ignore {MUPDF_PACKAGE} && python -I /work/draw.py'], check=True)
        drawn = json.loads((work / 'drawn.json').read_text(encoding='utf-8'))

        if MUPDF.exists():
            shutil.rmtree(MUPDF)
        MUPDF.mkdir(parents=True)
        licence = 'MIT (this repository); the embedded Noto Sans subsets are under the SIL Open Font License 1.1'
        tools = f'PyMuPDF {drawn["pymupdf"]} (MuPDF {drawn["mupdf"]}) in the Docker image {MUPDF_IMAGE}'
        entries = {}
        for file, digest in sorted(digests.items()):
            name = file[:-4]
            shutil.copyfile(work / file, MUPDF / file)
            pages = drawn['pages'][file]
            entries[file] = {
                'origin': f"Pragmatic.Documents.Pdf's managed renderer, rendering the reference document '{name}' of "
                          'tests/Pragmatic.Documents.Pdf.Tests/Parity/ReferenceDocuments.cs with MuPdfReferences.Options',
                'licence': licence,
                'producedBy': 'scripts/visual-references.py mupdf-pages, through TheReferenceSetIsWrittenTheSameEveryTimeTests '
                              'with PRAGMATIC_MUPDF_INPUTS_TO set: the input of the drawings beside it, not a reference itself',
                'date': TODAY,
                'documentSha256': digest,
                'sha256': hashlib.sha256((work / file).read_bytes()).hexdigest(),
                'pages': pages,
            }
            for page in range(1, pages + 1):
                png = f'{name}-page-{page}.png'
                shutil.copyfile(work / png, MUPDF / png)
                entries[png] = {
                    'origin': f'page {page} of {file}, beside it',
                    'licence': licence,
                    'producedBy': f'scripts/visual-references.py mupdf-pages, {tools}: '
                                  f'Page.get_pixmap(dpi={MUPDF_DPI}, alpha=False, annots=False), saved as PNG',
                    'date': TODAY,
                }
    write_manifest(MUPDF, entries)
    print(f'{len(digests)} documents, {sum(drawn["pages"].values())} pages drawn by {tools}')


COMMANDS = {'photographs': photographs, 'metrics': metric_fixtures, 'webp': webp_files, 'bmp': bmp_files, 'gif': gif_files,
            'ccitt': ccitt_files, 'icc': icc_files, 'exif': exif_files, 'exif-written': exif_written, 'xmp': xmp_files,
            'xmp-written': xmp_written, 'iptc': iptc_files, 'iptc-written': iptc_written, 'webp-written': webp_written,
            'tiff-written': tiff_written, 'operations': point_operations, 'analysis': analysis, 'placeholders': placeholders, 'smartcrop': smartcrop,
            'tiff': tiff_files, 'jpeg': jpeg_files, 'jpeg-kinds': jpeg_kinds, 'fonts': fonts, 'pdf-fonts': pdf_fonts, 'formats': format_files,
            'animations': animations, 'svg': svg_files, 'mupdf-pages': mupdf_pages}

if __name__ == '__main__':
    if len(sys.argv) != 2 or sys.argv[1] not in COMMANDS:
        sys.exit(f'usage: python -I scripts/visual-references.py {{{"|".join(COMMANDS)}}}')
    COMMANDS[sys.argv[1]]()
