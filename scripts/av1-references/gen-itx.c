/* Prints what libaom's C inverse transforms add to a prediction, for every transform size and every type that size
 * allows, at 8, 10 and 12 bits, and libaom's inverse Walsh-Hadamard transform of lossless blocks. Pragmatic.Imaging.Codecs.Tests
 * checks the managed transforms against these lines.
 *
 * One line a case: "size type bd: coefficients; prediction; result". Coefficients are in libaom's layout, column by
 * column, with at most 32 rows and columns (a 64-point transform codes only its first 32); prediction and result are
 * the block row by row. Type -1 is the Walsh-Hadamard transform, whose size is 4x4; its "bd" field is followed by the
 * end of block it takes. The coefficients are pseudo-random from a fixed seed, in three ranges: a few small low
 * frequencies, dense mid-range values, and dense values at the limit the decoder clamps dequantized coefficients to,
 * which reach every clamp inside the transform. */
#include <stdio.h>
#include <string.h>

#include "config/av1_rtcd.h"

#include "av1/common/av1_txfm.h"
#include "av1/common/blockd.h"
#include "av1/common/common_data.h"
#include "av1/common/enums.h"
#include "av1/common/idct.h"

static unsigned int state = 2463534242u;

static unsigned int next(void) {
  state ^= state << 13;
  state ^= state >> 17;
  state ^= state << 5;
  return state;
}

static int range(int limit) { return (int)(next() % (2u * (unsigned)limit + 1u)) - limit; }

static void print_case(int size, int type, int bd, int eob, const tran_low_t *coefficients, int count,
                       const uint16_t *prediction, const uint16_t *result, int w, int h) {
  if (type < 0)
    printf("%d %d %d %d:", size, type, bd, eob);
  else
    printf("%d %d %d:", size, type, bd);
  for (int i = 0; i < count; i++) printf(" %d", coefficients[i]);
  printf(";");
  for (int i = 0; i < w * h; i++) printf(" %d", prediction[(i / w) * MAX_TX_SIZE + i % w]);
  printf(";");
  for (int i = 0; i < w * h; i++) printf(" %d", result[(i / w) * MAX_TX_SIZE + i % w]);
  printf("\n");
}

static void fill(tran_low_t *coefficients, int rows, int cols, int regime, int bd) {
  const int count = rows * cols;
  memset(coefficients, 0, sizeof(tran_low_t) * MAX_TX_SQUARE);
  if (regime == 0) {
    for (int i = 0; i < 4; i++) {
      const int col = (int)(next() % (unsigned)(cols < 4 ? cols : 4));
      const int row = (int)(next() % (unsigned)(rows < 4 ? rows : 4));
      coefficients[col * rows + row] = range(256 << (bd - 8));
    }
    return;
  }
  const int limit = regime == 1 ? 1 << (bd + 2) : (1 << (bd + 7)) - 1;
  for (int i = 0; i < count; i++) coefficients[i] = range(limit);
}

int main(void) {
  static tran_low_t coefficients[MAX_TX_SQUARE];
  static uint16_t prediction[MAX_TX_SIZE * MAX_TX_SIZE];
  static uint16_t result[MAX_TX_SIZE * MAX_TX_SIZE];
  const int depths[3] = { 8, 10, 12 };

  for (int size = 0; size < TX_SIZES_ALL; size++) {
    const int w = tx_size_wide[size], h = tx_size_high[size];
    const int rows = h > 32 ? 32 : h, cols = w > 32 ? 32 : w;
    const TxSetType set = av1_get_ext_tx_set_type((TX_SIZE)size, 1, 0);
    for (int type = 0; type < TX_TYPES; type++) {
      if (!av1_ext_tx_used[set][type]) continue;
      for (int d = 0; d < 3; d++) {
        const int bd = depths[d];
        for (int regime = 0; regime < 3; regime++) {
          fill(coefficients, rows, cols, regime, bd);
          for (int i = 0; i < w * h; i++)
            prediction[(i / w) * MAX_TX_SIZE + i % w] = (uint16_t)(next() % (1u << bd));
          memcpy(result, prediction, sizeof(result));
          TxfmParam param = { 0 };
          param.tx_type = (TX_TYPE)type;
          param.tx_size = (TX_SIZE)size;
          param.eob = rows * cols;
          param.bd = bd;
          param.is_hbd = 1;
          param.tx_set_type = set;
          av1_highbd_inv_txfm_add_c(coefficients, CONVERT_TO_BYTEPTR(result), MAX_TX_SIZE, &param);
          print_case(size, type, bd, 0, coefficients, rows * cols, prediction, result, w, h);
        }
      }
    }
  }

  for (int d = 0; d < 3; d++) {
    const int bd = depths[d];
    for (int eob = 1; eob <= 16; eob += 15) {
      for (int trial = 0; trial < 3; trial++) {
        memset(coefficients, 0, sizeof(coefficients));
        // Lossless coefficients are the residual scaled by 4 (UNIT_QUANT_SHIFT), at most bd + 1 bits before it.
        const int limit = (1 << (bd + 3)) - 1;
        if (eob == 1)
          coefficients[0] = range(limit);
        else
          for (int i = 0; i < 16; i++) coefficients[i] = range(limit >> 2);
        for (int i = 0; i < 16; i++)
          prediction[(i / 4) * MAX_TX_SIZE + i % 4] = (uint16_t)(next() % (1u << bd));
        memcpy(result, prediction, sizeof(result));
        av1_highbd_iwht4x4_add(coefficients, CONVERT_TO_BYTEPTR(result), MAX_TX_SIZE, eob, bd);
        print_case(0, -1, bd, eob, coefficients, 16, prediction, result, 4, 4);
      }
    }
  }
  return 0;
}
