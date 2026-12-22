/* Writes libaom's inverse quantizer matrices to the file its argument names, as the decoder embeds them
 * (Av1/Decoding/Av1QuantizerMatrices.bin): for each of the 15 weighted levels, the luma matrices then the chroma
 * ones, each transform size that codes its own coefficients in libaom's TX_SIZE order (the 64-point sizes reuse their
 * 32-point matrix), one byte a coefficient, column by column as libaom holds coefficients. 15 * 2 * 3344 bytes. */
#include <stdio.h>

#include "av1/common/av1_common_int.h"
#include "av1/common/common_data.h"
#include "av1/common/quant_common.h"

int main(int argc, char **argv) {
  static CommonQuantParams params;
  if (argc != 2) {
    fprintf(stderr, "usage: gen-qm <output>\n");
    return 2;
  }
  av1_qm_init(&params, 3);
  FILE *out = fopen(argv[1], "wb");
  if (out == NULL) return 1;
  long total = 0;
  for (int level = 0; level < NUM_QM_LEVELS - 1; level++) {
    for (int plane = 0; plane < 2; plane++) {
      for (int size = 0; size < TX_SIZES_ALL; size++) {
        if (av1_get_adjusted_tx_size((TX_SIZE)size) != size) continue;
        const int count = tx_size_2d[size];
        fwrite(params.giqmatrix[level][plane][size], 1, (size_t)count, out);
        total += count;
      }
    }
  }
  fclose(out);
  return total == (long)(NUM_QM_LEVELS - 1) * 2 * 3344 ? 0 : 1;
}
