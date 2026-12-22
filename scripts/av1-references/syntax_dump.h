/*
 * The syntax libaom decodes, one line per element, written to stderr: the references the managed AV1 decoder's syntax
 * is checked against (Pragmatic.Imaging.Codecs.Tests, References/Av1). insert-hooks.py copies this file into
 * av1/decoder/ and calls it where libaom has just read each element; nothing here changes what libaom decodes.
 *
 * stderr is unbuffered, so the lines that four source files print come out in the order libaom read them. Decode with
 * one thread (--threads=1 --row-mt=0): the tiles are then read in order.
 *
 * Lines:
 *   S ...                     the sequence header
 *   F ...                     the frame header
 *   R plane unit type ...     a loop restoration unit's coefficients
 *   C mi_row mi_col strength  the CDEF strength of a 64x64 unit
 *   M plane rows cols ...     a palette's colour index map, its rows separated by '/'
 *   B mi_row mi_col ...       a block's mode info and transform size
 *   T plane row col ...       a transform block: its size, type, end of block, and each non-zero level by scan index
 *
 * syntax_dump_recon writes the reconstructed frame to a file of its own, not to stderr, and syntax_dump_stage the
 * frame after each loop filter.
 */
#ifndef AOM_AV1_DECODER_SYNTAX_DUMP_H_
#define AOM_AV1_DECODER_SYNTAX_DUMP_H_

#include <stdio.h>
#include <stdlib.h>

#include "av1/decoder/decoder.h"
#include "av1/decoder/detokenize.h"

static inline void syntax_dump_headers(const AV1Decoder *pbi) {
  const AV1_COMMON *const cm = &pbi->common;
  const SequenceHeader *const s = cm->seq_params;
  if (cm->show_existing_frame) return;
  fprintf(stderr,
          "S profile=%d still=%d reduced=%d timing=%d decoder_model=%d "
          "operating_points=%d idc=%d level=%d tier=%d width_bits=%d "
          "height_bits=%d max=%dx%d frame_ids=%d sb=%d filter_intra=%d "
          "edge_filter=%d interintra=%d masked=%d warped=%d dual_filter=%d "
          "order_hint=%d jnt_comp=%d ref_frame_mvs=%d screen_content=%d "
          "integer_mv=%d order_hint_bits=%d superres=%d cdef=%d restoration=%d "
          "bit_depth=%d mono=%d cicp=%d,%d,%d range=%d subsampling=%d,%d "
          "chroma_position=%d separate_uv=%d film_grain=%d\n",
          (int)s->profile, s->still_picture, s->reduced_still_picture_hdr,
          s->timing_info_present, s->decoder_model_info_present_flag,
          s->operating_points_cnt_minus_1 + 1, s->operating_point_idc[0],
          (int)s->seq_level_idx[0], s->tier[0], s->num_bits_width,
          s->num_bits_height, s->max_frame_width, s->max_frame_height,
          s->frame_id_numbers_present_flag,
          s->sb_size == BLOCK_128X128 ? 128 : 64, s->enable_filter_intra,
          s->enable_intra_edge_filter, s->enable_interintra_compound,
          s->enable_masked_compound, s->enable_warped_motion,
          s->enable_dual_filter, s->order_hint_info.enable_order_hint,
          s->order_hint_info.enable_dist_wtd_comp,
          s->order_hint_info.enable_ref_frame_mvs,
          s->force_screen_content_tools, s->force_integer_mv,
          s->order_hint_info.order_hint_bits_minus_1 + 1, s->enable_superres,
          s->enable_cdef, s->enable_restoration, (int)s->bit_depth,
          s->monochrome, (int)s->color_primaries,
          (int)s->transfer_characteristics, (int)s->matrix_coefficients,
          s->color_range, s->subsampling_x, s->subsampling_y,
          (int)s->chroma_sample_position, s->separate_uv_delta_q,
          s->film_grain_params_present);

  const FeatureFlags *const f = &cm->features;
  const CommonTileParams *const t = &cm->tiles;
  const CommonQuantParams *const q = &cm->quant_params;
  const int planes = s->monochrome ? 1 : 3;
  fprintf(stderr,
          "F type=%d show=%d showable=%d error_resilient=%d "
          "disable_cdf_update=%d screen_content=%d integer_mv=%d "
          "order_hint=%d primary_ref=%d refresh=%d size=%dx%d upscaled=%d "
          "superres_denominator=%d render=%dx%d intrabc=%d "
          "disable_frame_end_update=%d tiles=%dx%d uniform=%d",
          (int)cm->current_frame.frame_type, cm->show_frame, cm->showable_frame,
          f->error_resilient_mode, f->disable_cdf_update,
          f->allow_screen_content_tools, f->cur_frame_force_integer_mv,
          cm->current_frame.order_hint, f->primary_ref_frame,
          cm->current_frame.refresh_frame_flags, cm->width, cm->height,
          cm->superres_upscaled_width, cm->superres_scale_denominator,
          cm->render_width, cm->render_height, f->allow_intrabc,
          f->refresh_frame_context == REFRESH_FRAME_CONTEXT_DISABLED, t->cols,
          t->rows, t->uniform_spacing);
  fprintf(stderr, " col_starts=");
  for (int i = 0; i <= t->cols; i++)
    fprintf(stderr, i ? ",%d" : "%d", t->col_start_sb[i]);
  fprintf(stderr, " row_starts=");
  for (int i = 0; i <= t->rows; i++)
    fprintf(stderr, i ? ",%d" : "%d", t->row_start_sb[i]);
  if (t->cols * t->rows > 1)
    fprintf(stderr, " context_tile=%d tile_size_bytes=%d",
            pbi->context_update_tile_id, pbi->tile_size_bytes);
  fprintf(stderr, " q=%d dq=%d,%d,%d,%d,%d qm=%d", q->base_qindex,
          q->y_dc_delta_q, q->u_dc_delta_q, q->u_ac_delta_q, q->v_dc_delta_q,
          q->v_ac_delta_q, q->using_qmatrix);
  if (q->using_qmatrix)
    fprintf(stderr, " qm_levels=%d,%d,%d", q->qmatrix_level_y,
            q->qmatrix_level_u, q->qmatrix_level_v);
  const struct segmentation *const seg = &cm->seg;
  fprintf(stderr, " segmentation=%d", seg->enabled);
  if (seg->enabled) {
    fprintf(stderr, " segment_map=%d,%d,%d preskip=%d last_active=%d",
            seg->update_map, seg->temporal_update, seg->update_data,
            seg->segid_preskip, seg->last_active_segid);
    for (int i = 0; i < MAX_SEGMENTS; i++) {
      fprintf(stderr, " seg%d=", i);
      int any = 0;
      for (int j = 0; j < SEG_LVL_MAX; j++) {
        if (!(seg->feature_mask[i] & (1u << j))) continue;
        fprintf(stderr, any ? ",%d:%d" : "%d:%d", j, seg->feature_data[i][j]);
        any = 1;
      }
      if (!any) fprintf(stderr, "-");
    }
  }
  const DeltaQInfo *const d = &cm->delta_q_info;
  fprintf(stderr, " delta_q=%d", d->delta_q_present_flag);
  if (d->delta_q_present_flag)
    fprintf(stderr, " delta_q_res=%d delta_lf=%d delta_lf_res=%d delta_lf_multi=%d",
            d->delta_q_res, d->delta_lf_present_flag, d->delta_lf_res,
            d->delta_lf_multi);
  fprintf(stderr, " coded_lossless=%d all_lossless=%d", f->coded_lossless,
          f->all_lossless);
  const struct loopfilter *const lf = &cm->lf;
  if (!f->coded_lossless && !f->allow_intrabc) {
    fprintf(stderr, " lf=%d,%d", lf->filter_level[0], lf->filter_level[1]);
    if (planes > 1 && (lf->filter_level[0] || lf->filter_level[1]))
      fprintf(stderr, ",%d,%d", lf->filter_level_u, lf->filter_level_v);
    fprintf(stderr, " sharpness=%d lf_deltas=%d", lf->sharpness_level,
            lf->mode_ref_delta_enabled);
    if (lf->mode_ref_delta_enabled) {
      fprintf(stderr, " lf_update=%d ref_deltas=", lf->mode_ref_delta_update);
      for (int i = 0; i < REF_FRAMES; i++)
        fprintf(stderr, i ? ",%d" : "%d", lf->ref_deltas[i]);
      fprintf(stderr, " mode_deltas=%d,%d", lf->mode_deltas[0],
              lf->mode_deltas[1]);
    }
  }
  const CdefInfo *const c = &cm->cdef_info;
  if (!f->coded_lossless && s->enable_cdef && !f->allow_intrabc) {
    fprintf(stderr, " cdef_damping=%d cdef_bits=%d cdef=", c->cdef_damping,
            c->cdef_bits);
    for (int i = 0; i < (1 << c->cdef_bits); i++)
      fprintf(stderr, i ? ",%d" : "%d", c->cdef_strengths[i]);
    if (planes > 1) {
      fprintf(stderr, " cdef_uv=");
      for (int i = 0; i < (1 << c->cdef_bits); i++)
        fprintf(stderr, i ? ",%d" : "%d", c->cdef_uv_strengths[i]);
    }
  }
  int restored = 0;
  fprintf(stderr, " lr=");
  for (int p = 0; p < planes; p++) {
    fprintf(stderr, p ? ",%d" : "%d", (int)cm->rst_info[p].frame_restoration_type);
    restored |= cm->rst_info[p].frame_restoration_type != RESTORE_NONE;
  }
  if (restored) {
    fprintf(stderr, " lr_units=");
    for (int p = 0; p < planes; p++)
      fprintf(stderr, p ? ",%d" : "%d", cm->rst_info[p].restoration_unit_size);
  }
  fprintf(stderr, " tx_mode=%d reduced_tx_set=%d", (int)f->tx_mode,
          f->reduced_tx_set_used);
  const aom_film_grain_t *const g = &cm->film_grain_params;
  fprintf(stderr, " grain=%d", g->apply_grain);
  if (g->apply_grain) {
    fprintf(stderr, " grain_seed=%d grain_update=%d grain_y=", g->random_seed,
            g->update_parameters);
    for (int i = 0; i < g->num_y_points; i++)
      fprintf(stderr, i ? ",%d:%d" : "%d:%d", g->scaling_points_y[i][0],
              g->scaling_points_y[i][1]);
    fprintf(stderr, " grain_cfl=%d grain_cb=", g->chroma_scaling_from_luma);
    for (int i = 0; i < g->num_cb_points; i++)
      fprintf(stderr, i ? ",%d:%d" : "%d:%d", g->scaling_points_cb[i][0],
              g->scaling_points_cb[i][1]);
    fprintf(stderr, " grain_cr=");
    for (int i = 0; i < g->num_cr_points; i++)
      fprintf(stderr, i ? ",%d:%d" : "%d:%d", g->scaling_points_cr[i][0],
              g->scaling_points_cr[i][1]);
    const int luma = 2 * g->ar_coeff_lag * (g->ar_coeff_lag + 1);
    const int chroma = luma + (g->num_y_points > 0);
    fprintf(stderr, " grain_shift=%d grain_lag=%d grain_ar_y=", g->scaling_shift,
            g->ar_coeff_lag);
    for (int i = 0; g->num_y_points && i < luma; i++)
      fprintf(stderr, i ? ",%d" : "%d", g->ar_coeffs_y[i]);
    fprintf(stderr, " grain_ar_cb=");
    for (int i = 0; (g->num_cb_points || g->chroma_scaling_from_luma) && i < chroma; i++)
      fprintf(stderr, i ? ",%d" : "%d", g->ar_coeffs_cb[i]);
    fprintf(stderr, " grain_ar_cr=");
    for (int i = 0; (g->num_cr_points || g->chroma_scaling_from_luma) && i < chroma; i++)
      fprintf(stderr, i ? ",%d" : "%d", g->ar_coeffs_cr[i]);
    fprintf(stderr, " grain_ar_shift=%d grain_scale_shift=%d", g->ar_coeff_shift,
            g->grain_scale_shift);
    if (g->num_cb_points)
      fprintf(stderr, " grain_cb_mult=%d,%d,%d", g->cb_mult, g->cb_luma_mult,
              g->cb_offset);
    if (g->num_cr_points)
      fprintf(stderr, " grain_cr_mult=%d,%d,%d", g->cr_mult, g->cr_luma_mult,
              g->cr_offset);
    fprintf(stderr, " grain_overlap=%d grain_clip=%d", g->overlap_flag,
            g->clip_to_restricted_range);
  }
  fprintf(stderr, "\n");
}

static inline void syntax_dump_lr(const RestorationUnitInfo *rui, int plane,
                                  int unit) {
  fprintf(stderr, "R %d %d %d", plane, unit, (int)rui->restoration_type);
  if (rui->restoration_type == RESTORE_WIENER)
    fprintf(stderr, " %d,%d,%d;%d,%d,%d", rui->wiener_info.vfilter[0],
            rui->wiener_info.vfilter[1], rui->wiener_info.vfilter[2],
            rui->wiener_info.hfilter[0], rui->wiener_info.hfilter[1],
            rui->wiener_info.hfilter[2]);
  if (rui->restoration_type == RESTORE_SGRPROJ)
    fprintf(stderr, " %d:%d,%d", rui->sgrproj_info.ep,
            rui->sgrproj_info.xqd[0], rui->sgrproj_info.xqd[1]);
  fprintf(stderr, "\n");
}

static inline void syntax_dump_cdef(int mi_row, int mi_col, int strength) {
  fprintf(stderr, "C %d %d %d\n", mi_row, mi_col, strength);
}

static inline void syntax_dump_palette(int plane, const Av1ColorMapParam *p) {
  fprintf(stderr, "M %d %d %d ", plane, p->rows, p->cols);
  for (int y = 0; y < p->rows; y++) {
    if (y) fprintf(stderr, "/");
    for (int x = 0; x < p->cols; x++)
      fprintf(stderr, "%d", p->color_map[y * p->plane_width + x]);
  }
  fprintf(stderr, "\n");
}

static inline void syntax_dump_block(const AV1Decoder *pbi,
                                     const MACROBLOCKD *xd) {
  const AV1_COMMON *const cm = &pbi->common;
  const MB_MODE_INFO *const m = xd->mi[0];
  fprintf(stderr, "B %d %d bs=%dx%d p=%d skip=%d seg=%d q=%d", xd->mi_row,
          xd->mi_col, block_size_wide[m->bsize], block_size_high[m->bsize],
          (int)m->partition, m->skip_txfm, m->segment_id, m->current_qindex);
  if (m->use_intrabc) {
    fprintf(stderr, " ibc=%d,%d", m->mv[0].as_mv.row, m->mv[0].as_mv.col);
  } else {
    fprintf(stderr, " y=%d,%d", (int)m->mode, m->angle_delta[0]);
    if (!cm->seq_params->monochrome && xd->is_chroma_ref) {
      fprintf(stderr, " uv=%d,%d", (int)m->uv_mode, m->angle_delta[1]);
      if (m->uv_mode == UV_CFL_PRED)
        fprintf(stderr, " cfl=%d,%d", m->cfl_alpha_idx, m->cfl_alpha_signs);
    }
    const PALETTE_MODE_INFO *const pmi = &m->palette_mode_info;
    if (pmi->palette_size[0]) {
      fprintf(stderr, " py=");
      for (int i = 0; i < pmi->palette_size[0]; i++)
        fprintf(stderr, i ? ",%d" : "%d", pmi->palette_colors[i]);
    }
    if (pmi->palette_size[1]) {
      fprintf(stderr, " puv=");
      for (int i = 0; i < pmi->palette_size[1]; i++)
        fprintf(stderr, i ? ",%d" : "%d",
                pmi->palette_colors[PALETTE_MAX_SIZE + i]);
      fprintf(stderr, ";");
      for (int i = 0; i < pmi->palette_size[1]; i++)
        fprintf(stderr, i ? ",%d" : "%d",
                pmi->palette_colors[2 * PALETTE_MAX_SIZE + i]);
    }
    if (m->filter_intra_mode_info.use_filter_intra)
      fprintf(stderr, " fi=%d", (int)m->filter_intra_mode_info.filter_intra_mode);
  }
  fprintf(stderr, " tx=%dx%d", tx_size_wide[m->tx_size],
          tx_size_high[m->tx_size]);
  const DeltaQInfo *const d = &cm->delta_q_info;
  if (d->delta_lf_present_flag) {
    if (d->delta_lf_multi) {
      const int count = cm->seq_params->monochrome ? FRAME_LF_COUNT - 2
                                                   : FRAME_LF_COUNT;
      fprintf(stderr, " dlf=");
      for (int i = 0; i < count; i++)
        fprintf(stderr, i ? ",%d" : "%d", xd->delta_lf[i]);
    } else {
      fprintf(stderr, " dlf=%d", xd->delta_lf_from_base);
    }
  }
  fprintf(stderr, "\n");
}

static inline void syntax_dump_txb_empty(const MACROBLOCKD *xd, int plane,
                                         int row, int col, TX_SIZE tx_size) {
  (void)xd;
  fprintf(stderr, "T %d %d %d %dx%d eob=0\n", plane, row, col,
          tx_size_wide[tx_size], tx_size_high[tx_size]);
}

static inline void syntax_dump_txb_begin(const MACROBLOCKD *xd, int plane,
                                         int row, int col, TX_SIZE tx_size,
                                         TX_TYPE tx_type, int eob) {
  (void)xd;
  fprintf(stderr, "T %d %d %d %dx%d type=%d eob=%d", plane, row, col,
          tx_size_wide[tx_size], tx_size_high[tx_size], (int)tx_type, eob);
}

static inline void syntax_dump_txb_level(int c, int level) {
  fprintf(stderr, " %d:%d", c, level);
}

static inline void syntax_dump_txb_end(void) { fprintf(stderr, "\n"); }

/*
 * The frame as the tiles reconstruct it, before the deblocking filter, CDEF, superres and loop restoration: each coded
 * plane in turn, row by row, one byte a sample at 8 bits and two (little-endian) above. Written to the file the
 * environment variable SYNTAX_DUMP_RECON names, and only when it is set.
 */
static inline void syntax_dump_recon(const AV1_COMMON *cm) {
  const char *path = getenv("SYNTAX_DUMP_RECON");
  if (path == NULL) return;
  FILE *out = fopen(path, "wb");
  if (out == NULL) return;
  const YV12_BUFFER_CONFIG *const buf = &cm->cur_frame->buf;
  const int high = (buf->flags & YV12_FLAG_HIGHBITDEPTH) != 0;
  const int planes = av1_num_planes(cm);
  for (int plane = 0; plane < planes; plane++) {
    const int ssx = plane ? cm->seq_params->subsampling_x : 0;
    const int ssy = plane ? cm->seq_params->subsampling_y : 0;
    const int width = (cm->width + ssx) >> ssx;
    const int height = (cm->height + ssy) >> ssy;
    const int stride = buf->strides[plane ? 1 : 0];
    for (int row = 0; row < height; row++) {
      if (high) {
        const uint16_t *line =
            CONVERT_TO_SHORTPTR(buf->buffers[plane]) + (size_t)row * stride;
        for (int col = 0; col < width; col++) {
          fputc(line[col] & 0xff, out);
          fputc(line[col] >> 8, out);
        }
      } else {
        fwrite(buf->buffers[plane] + (size_t)row * stride, 1, width, out);
      }
    }
  }
  fclose(out);
}

/*
 * The frame after one of the loop filters, in syntax_dump_recon's layout, to the file the environment variable
 * `variable` names: SYNTAX_DUMP_DEBLOCKED after the deblocking filter, SYNTAX_DUMP_CDEF after CDEF,
 * SYNTAX_DUMP_UPSCALED after superres and SYNTAX_DUMP_FILTERED after loop restoration, which is the frame libaom
 * outputs before any film grain. A stage libaom skips writes nothing. The widths are the buffer's own, which superres
 * widens.
 */
static inline void syntax_dump_stage(const AV1_COMMON *cm,
                                     const char *variable) {
  const char *path = getenv(variable);
  if (path == NULL) return;
  FILE *out = fopen(path, "wb");
  if (out == NULL) return;
  const YV12_BUFFER_CONFIG *const buf = &cm->cur_frame->buf;
  const int high = (buf->flags & YV12_FLAG_HIGHBITDEPTH) != 0;
  const int planes = av1_num_planes(cm);
  for (int plane = 0; plane < planes; plane++) {
    const int width = buf->crop_widths[plane ? 1 : 0];
    const int height = buf->crop_heights[plane ? 1 : 0];
    const int stride = buf->strides[plane ? 1 : 0];
    for (int row = 0; row < height; row++) {
      if (high) {
        const uint16_t *line =
            CONVERT_TO_SHORTPTR(buf->buffers[plane]) + (size_t)row * stride;
        for (int col = 0; col < width; col++) {
          fputc(line[col] & 0xff, out);
          fputc(line[col] >> 8, out);
        }
      } else {
        fwrite(buf->buffers[plane] + (size_t)row * stride, 1, width, out);
      }
    }
  }
  fclose(out);
}

#endif  // AOM_AV1_DECODER_SYNTAX_DUMP_H_
