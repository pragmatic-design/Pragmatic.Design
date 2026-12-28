"""The JBIG2 references of Pragmatic.Imaging.Codecs.Tests (References/Jbig2): JBIG2 streams, and jbig2dec's decode of
each as a PBM. Runs in the image the Dockerfile beside it builds:

    docker build -t pragmatic-jbig2-references scripts/jbig2-references
    docker run --rm -v <repository>:/repo pragmatic-jbig2-references

The streams come from two coders. jbig2enc writes what it writes (a generic region, template 0, with and without
typical prediction, as a file and as PDF's embedded stream; and in symbol mode a symbol dictionary and a text region,
as a file and as PDF's globals and page). The script's own coder writes what jbig2enc does not: in generic_cases.py,
generic templates 1 to 3 and moved adaptive pixels, MMR, refinement regions (both templates, typical prediction, the page and an intermediate
region as the reference), the combination operators, a striped page of unknown height with a region of unknown length,
a page whose default pixel is black, a file in random-access organisation; and, in symbol_cases.py, symbol dictionaries
and text regions in arithmetic and Huffman coding, with refinement, aggregation, table segments and retained contexts,
and pattern dictionaries with halftone regions.

A reference is never produced by the code it checks: each PBM is jbig2dec's output, and the script stops unless it is
also the image that was coded, so a stream this coder got wrong never becomes a reference. jbig2enc's symbol mode is
lossy, and has no image coded to compare with: there the script stops unless PDFBox decodes the stream as jbig2dec does.
Apache PDFBox's decoder reads every stream too, and the manifest says where it agrees. The cases where jbig2dec 0.20
departs from T.88 are the exception (JBIG2DEC_DIFFERS): their PBM is the image coded, the script requires PDFBox to
decode them to it and jbig2dec still to decode them otherwise."""

import datetime
import json
import pathlib
import subprocess
import tempfile

import numpy as np
from PIL import Image

from generic_cases import cases, coffee, text_page
from segments import Segment, embedded_page
from symbol_cases import symbol_cases

REPO = pathlib.Path('/repo')
OUT = REPO / 'Pragmatic.Imaging/tests/Pragmatic.Imaging.Codecs.Tests/References/Jbig2'
TODAY = datetime.date.today().isoformat()


def read_pbm(path):
    raw = path.read_bytes()
    fields, at = [], 0
    while len(fields) < 3:
        while raw[at:at + 1].isspace():
            at += 1
        if raw[at:at + 1] == b'#':
            at = raw.index(b'\n', at)
            continue
        start = at
        while not raw[at:at + 1].isspace():
            at += 1
        fields.append(raw[start:at])
    if fields[0] != b'P4':
        raise SystemExit(f'{path}: not a binary PBM')
    width, height = int(fields[1]), int(fields[2])
    rows = np.frombuffer(raw[at + 1:], np.uint8).reshape(height, -1)
    return np.unpackbits(rows, axis=1)[:, :width]


def write_pbm(path, bits):
    height, width = bits.shape
    path.write_bytes(f'P4\n{width} {height}\n'.encode('ascii') + np.packbits(bits, axis=1).tobytes())


HUFFMAN_REFINEMENT = ('with Huffman coding jbig2dec decodes a refined symbol\'s bitmap with the arithmetic decoder it started '
                      'on the first byte of the segment\'s data (jbig2_text.c and jbig2_symbol_dict.c pass their `as` to '
                      'jbig2_decode_refinement_region), where 6.4.11 (5) and 6.5.8.2.2 decode the BMSIZE bytes that follow '
                      'the size, at a byte boundary')


# The cases jbig2dec 0.20 decodes otherwise than T.88 says. Their PBM is the image coded, which PDFBox must decode them
# to, and the script requires jbig2dec still to differ, so a jbig2dec that comes to agree takes the reference back.
JBIG2DEC_DIFFERS = {
    'refine-page-offset': 'jbig2dec refines against the whole page at the region\'s own coordinates (jbig2_refinement.c: '
                          '"TODO: subset the image if appropriate"), where 7.4.7.4 takes the page restricted to the region',
    'refine-page-template1-tpgr': 'jbig2dec codes template 1\'s SLTP bit in the context of the reference pixel right of the '
                                  'centre (0x40 in jbig2_refinement.c), where 6.3.5.6 (Figure 15) has the centre pixel, as for '
                                  'template 0, and as PDFBox and PDFium (JBig2_GrrdProc.cpp, its 0x0008) read it',
    'refine-intermediate': 'jbig2dec does not implement intermediate generic regions ("unhandled segment type '
                           '\'intermediate generic region\' (NYI)")',
    'symbols-aggregate-template0': 'jbig2dec gives the text region of an aggregate symbol the dictionary\'s refinement template but not '
                         'its adaptive pixels (jbig2_symbol_dict.c sets tparams.SBRTEMPLATE and never tparams.sbrat), where '
                         'Table 17 has SBRAT = SDRAT; its refinement then refuses the pixels it reads ("adaptive template '
                         'pixel is out of field")',
    'symbols-retained-contexts': 'jbig2dec does not implement retained bitmap coding contexts: it decodes nothing of a '
                                 'dictionary that uses them ("segment marks bitmap coding context as used (NYI)", '
                                 'jbig2_symbol_dict.c 7.4.2.2 (3, 4))',
    'halftone-skip': 'jbig2dec fills a halftone region whose HDEFPIXEL is 1 with bytes of 1 (jbig2_halftone.c, '
                     '"memset(image->data, params->HDEFPIXEL, ...)"), one black pixel in eight, where 6.6.5 (1) fills it '
                     'black',
    'symbols-huffman-aggregate': HUFFMAN_REFINEMENT,
    'symbols-huffman-refine': HUFFMAN_REFINEMENT,
}


PDFBOX = 'Apache PDFBox jbig2-imageio 3.0.5 (Maven Central, SHA-256 pinned in the Dockerfile)'


def pdfbox(path, out):
    """PDFBox's decode of path, or the reason it gives for not decoding it."""
    run = subprocess.run(['java', '-cp', '/tools/jbig2-imageio.jar', '/tools/Decode.java', str(path), str(out)],
                         capture_output=True, text=True)
    if run.returncode != 0:
        return (run.stderr.strip().splitlines() or ['no message'])[0]
    return read_pbm(out)


def jbig2dec(path, out, is_embedded):
    subprocess.run(['jbig2dec', '-q', '-t', 'pbm', *(['-e'] if is_embedded else []), '-o', str(out), str(path)], check=True)
    return read_pbm(out)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for old in list(OUT.glob('*.jb2')) + list(OUT.glob('*.pbm')):
        old.unlink()
    dec = subprocess.run(['jbig2dec', '--version'], capture_output=True, text=True).stdout.strip()
    enc = subprocess.run(['jbig2', '--version'], capture_output=True, text=True)
    enc = (enc.stdout + enc.stderr).strip().splitlines()[0]
    entries = {}
    pdfbox_says = {}
    picture = coffee()
    with tempfile.TemporaryDirectory() as work:
        work = pathlib.Path(work)
        Image.fromarray((1 - picture) * 255).convert('1').save(work / 'coffee.png')
        produced = []
        for name, options, is_embedded, what in (
                ('jbig2enc-generic', [], False, 'a file, generic region, template 0'),
                ('jbig2enc-generic-tpgd', ['-d'], False, 'a file, generic region, template 0, typical prediction'),
                ('jbig2enc-generic-pdf', ['-p'], True, 'PDF\'s embedded stream (-p), generic region, template 0')):
            coded = subprocess.run(['jbig2', *options, str(work / 'coffee.png')], capture_output=True, check=True).stdout
            produced.append((name, coded, is_embedded, picture,
                             f'the thresholded coffee crop coded by jbig2enc {" ".join(options)}: {what}'.replace('  ', ' ')))

        # Symbol mode, lossy: no image coded to compare with (None), and PDFBox must decode as jbig2dec does.
        Image.fromarray((1 - text_page()) * 255).convert('1').save(work / 'text.png')
        coded = subprocess.run(['jbig2', '-s', str(work / 'text.png')], capture_output=True, check=True).stdout
        produced.append(('jbig2enc-symbols', coded, False, None, 'lines of generated glyphs coded by jbig2enc -s: a file, a '
                                                                 'symbol dictionary and a text region'))
        subprocess.run(['jbig2', '-s', '-p', '-b', str(work / 'symbols'), str(work / 'text.png')], capture_output=True, check=True)
        coded = (work / 'symbols.sym').read_bytes() + (work / 'symbols.0000').read_bytes()
        produced.append(('jbig2enc-symbols-pdf', coded, True, None, 'lines of generated glyphs coded by jbig2enc -s -p: PDF\'s '
                                                                    'JBIG2Globals (the symbol dictionary) then its page stream'))

        for name, coded, is_embedded, expected, what in produced + cases() + symbol_cases(Segment, embedded_page):
            source = OUT / f'{name}.jb2'
            source.write_bytes(coded)
            decoded = jbig2dec(source, OUT / f'{name}.pbm', is_embedded)
            lossy = expected is None
            if lossy:
                expected = decoded
            if name in JBIG2DEC_DIFFERS:
                if decoded.shape == expected.shape and np.array_equal(decoded, expected):
                    raise SystemExit(f'{name}: jbig2dec now gives back the image coded; take its PBM as the reference')
                write_pbm(OUT / f'{name}.pbm', expected)
            elif decoded.shape != expected.shape:
                raise SystemExit(f'{name}: jbig2dec gives a page of {decoded.shape}, not {expected.shape}')
            elif not np.array_equal(decoded, expected):
                rows, columns = np.nonzero(decoded != expected)
                raise SystemExit(f'{name}: jbig2dec does not give back the image coded: {len(rows)} pixels differ, the first at '
                                 f'row {rows[0]}, column {columns[0]}')
            second = pdfbox(source, work / f'{name}.pdfbox.pbm')
            if isinstance(second, str):
                pdfbox_says[name] = f'does not decode it: {second}'
            elif second.shape != expected.shape:
                pdfbox_says[name] = f'gives a page of {second.shape}, not {expected.shape}'
            elif not np.array_equal(second, expected):
                pdfbox_says[name] = f'differs in {np.count_nonzero(second != expected)} pixels'
            if name in JBIG2DEC_DIFFERS and name in pdfbox_says:
                raise SystemExit(f'{name}: jbig2dec departs from T.88 here, and PDFBox {pdfbox_says[name]}')
            if lossy and name in pdfbox_says:
                raise SystemExit(f'{name}: no image was coded to check jbig2dec with, and PDFBox {pdfbox_says[name]}')
            coder = 'jbig2enc' if name.startswith('jbig2enc') else 'scripts/jbig2-references/make-references.py'
            licence = ('CC0 by the photographer (Rachel Michetti), as Photographs/references.json records' if 'coffee' in what
                       else 'no licence needed: generated pixels')
            entries[f'{name}.jb2'] = {
                'origin': 'skimage.data.coffee (Pragmatic.Imaging.Tests/References/Photographs/coffee.png), thresholded at 110'
                          if 'coffee' in what else 'synthetic, drawn by the script',
                'licence': licence,
                'producedBy': f'{coder} ({enc if coder == "jbig2enc" else "its own MQ coder"}): {what}',
                'embedded': is_embedded,
                'date': TODAY,
            }
            entries[f'{name}.pbm'] = {
                'origin': f'{name}.jb2',
                'licence': licence,
                'producedBy': f'the image the script coded, which {PDFBOX} decodes it to; not jbig2dec\'s decode: {JBIG2DEC_DIFFERS[name]}'
                              if name in JBIG2DEC_DIFFERS
                              else f'{dec}: jbig2dec -t pbm{" -e" if is_embedded else ""}; jbig2enc\'s symbol mode is lossy, '
                                   f'so there is no image coded to check it with, and {PDFBOX} decodes it alike'
                              if lossy
                              else f'{dec}: jbig2dec -t pbm{" -e" if is_embedded else ""}, checked by the script to be the image coded; '
                                   + (f'PDFBox {pdfbox_says[name]}' if name in pdfbox_says else f'{PDFBOX} decodes it alike'),
                'date': TODAY,
            }
    manifest = {
        'about': 'Every reference in this directory, with what produced it. Regenerate with '
                 'scripts/jbig2-references (its Dockerfile); a reference is never produced by the code it checks.',
        'references': dict(sorted(entries.items())),
    }
    (OUT / 'references.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8', newline='\n')
    print(f'{len(entries)} files written to {OUT}')
    for name, what in sorted(pdfbox_says.items()):
        print(f'PDFBox on {name}: {what}')


if __name__ == '__main__':
    main()
