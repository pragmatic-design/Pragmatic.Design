"""Calls syntax_dump.h where libaom has just read each syntax element. Each insertion is anchored on text that must
occur exactly once in its file, so a libaom whose code moved fails here instead of dumping something else."""

import pathlib
import shutil
import sys

aom = pathlib.Path(sys.argv[1])
here = pathlib.Path(__file__).parent
shutil.copy(here / 'syntax_dump.h', aom / 'av1' / 'decoder' / 'syntax_dump.h')

INCLUDE = '#include "av1/decoder/syntax_dump.h"\n'

# (file, anchor, text placed before the anchor, text placed after it)
HOOKS = [
    ('av1/decoder/decodeframe.c',
     '  read_uncompressed_header(pbi, rb);\n',
     '', '  syntax_dump_headers(pbi);\n'),
    ('av1/decoder/decodeframe.c',
     '  av1_alloc_cdef_buffers(cm, &pbi->cdef_worker, &pbi->cdef_sync,\n',
     '  syntax_dump_recon(cm);\n', ''),
    ('av1/decoder/decodeframe.c',
     '    const int do_cdef =\n        !pbi->skip_loop_filter && !cm->features.coded_lossless &&\n',
     '    syntax_dump_stage(cm, "SYNTAX_DUMP_DEBLOCKED");\n', ''),
    ('av1/decoder/decodeframe.c',
     '      superres_post_decode(pbi);\n',
     '      syntax_dump_stage(cm, "SYNTAX_DUMP_CDEF");\n',
     '      syntax_dump_stage(cm, "SYNTAX_DUMP_UPSCALED");\n'),
    ('av1/decoder/decodeframe.c',
     '  if (!pbi->dcb.corrupted) {\n    if (cm->features.refresh_frame_context == REFRESH_FRAME_CONTEXT_BACKWARD) {\n',
     '  syntax_dump_stage(cm, "SYNTAX_DUMP_FILTERED");\n', ''),
    ('av1/decoder/decodeframe.c',
     '\n}\n\nstatic inline void setup_loopfilter(',
     '\n  syntax_dump_lr(rui, plane, runit_idx);', ''),
    ('av1/decoder/decodeframe.c',
     '  if (cm->delta_q_info.delta_q_present_flag) {\n    for (int i = 0; i < MAX_SEGMENTS; i++) {',
     '  syntax_dump_block(pbi, xd);\n', ''),
    ('av1/decoder/decodemv.c',
     '    xd->cdef_transmitted[index] = true;\n',
     '', '    syntax_dump_cdef(xd->mi_row & first_block_mask, xd->mi_col & first_block_mask, mbmi->cdef_strength);\n'),
    ('av1/decoder/detokenize.c',
     '  decode_color_map_tokens(&params, r);\n',
     '', '  syntax_dump_palette(plane, &params);\n'),
    ('av1/decoder/decodetxb.c',
     '      xd->tx_type_map[blk_row * xd->tx_type_map_stride + blk_col] = DCT_DCT;\n    }\n    return 0;',
     '', ''),
    ('av1/decoder/decodetxb.c',
     '  for (int c = 0; c < *eob; ++c) {\n    const int pos = scan[c];\n    uint8_t sign;',
     '  syntax_dump_txb_begin(xd, plane, blk_row, blk_col, tx_size, tx_type, *eob);\n', ''),
    ('av1/decoder/decodetxb.c',
     '      if (c == 0) dc_val = sign ? -level : level;\n',
     '', '      syntax_dump_txb_level(c, sign ? -level : level);\n'),
    ('av1/decoder/decodetxb.c',
     '  cul_level = AOMMIN(COEFF_CONTEXT_MASK, cul_level);\n',
     '  syntax_dump_txb_end();\n', ''),
]

# The empty transform block: before its 'return 0;', which the anchor above only locates.
EMPTY = ('      xd->tx_type_map[blk_row * xd->tx_type_map_stride + blk_col] = DCT_DCT;\n    }\n    return 0;',
         '      xd->tx_type_map[blk_row * xd->tx_type_map_stride + blk_col] = DCT_DCT;\n    }\n'
         '    syntax_dump_txb_empty(xd, plane, blk_row, blk_col, tx_size);\n    return 0;')

sources = {}
for name, anchor, before, after in HOOKS:
    text = sources.get(name)
    if text is None:
        text = (aom / name).read_text()
        first = text.index('#include')
        text = text[:first] + INCLUDE + text[first:]
    count = text.count(anchor)
    if count != 1:
        sys.exit(f'{name}: the anchor occurs {count} times, not once: {anchor!r}')
    if (name, anchor) == ('av1/decoder/decodetxb.c', EMPTY[0]):
        text = text.replace(EMPTY[0], EMPTY[1])
    else:
        text = text.replace(anchor, before + anchor + after)
    sources[name] = text

for name, text in sources.items():
    (aom / name).write_text(text)
print('hooks inserted in', ', '.join(sorted(sources)))
