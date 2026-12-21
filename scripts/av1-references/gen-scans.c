/* Prints libaom's scan order for every transform size and type, one line each: "size type: positions". The managed
 * decoder derives its scans by rule; Pragmatic.Imaging.Codecs.Tests checks that rule against these lines. */
#include <stdio.h>

#include "av1/common/common_data.h"
#include "av1/common/scan.h"

int main(void) {
  for (int size = 0; size < TX_SIZES_ALL; size++) {
    const int area = av1_get_max_eob((TX_SIZE)size);
    for (int type = 0; type < TX_TYPES; type++) {
      const int16_t *scan = av1_scan_orders[size][type].scan;
      printf("%d %d:", size, type);
      for (int i = 0; i < area; i++) printf(" %d", scan[i]);
      printf("\n");
    }
  }
  return 0;
}
