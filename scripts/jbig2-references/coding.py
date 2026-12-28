"""The MQ encoder of T.88 Annex E and the generic and refinement templates, which every coder of the references shares."""

import numpy as np

# T.88 Table E.1.
QE = [0x5601, 0x3401, 0x1801, 0x0AC1, 0x0521, 0x0221, 0x5601, 0x5401, 0x4801, 0x3801, 0x3001, 0x2401, 0x1C01, 0x1601,
      0x5601, 0x5401, 0x5101, 0x4801, 0x3801, 0x3401, 0x3001, 0x2801, 0x2401, 0x2201, 0x1C01, 0x1801, 0x1601, 0x1401,
      0x1201, 0x1101, 0x0AC1, 0x09C1, 0x08A1, 0x0521, 0x0441, 0x02A1, 0x0221, 0x0141, 0x0111, 0x0085, 0x0049, 0x0025,
      0x0015, 0x0009, 0x0005, 0x0001, 0x5601]
NMPS = [1, 2, 3, 4, 5, 38, 7, 8, 9, 10, 11, 12, 13, 29, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30,
        31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 45, 46]
NLPS = [1, 6, 9, 12, 29, 33, 6, 14, 14, 14, 17, 18, 20, 21, 14, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 23, 24, 25, 26,
        27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 46]
SWITCH = [1, 0, 0, 0, 0, 0, 1] + [0] * 7 + [1] + [0] * 32


class MqEncoder:
    """The MQ encoder of T.88 Annex E (software convention): ENCODE, RENORME, BYTEOUT and FLUSH, which ends the data
    with 0xFFAC."""

    def __init__(self):
        self.a, self.c, self.ct = 0x8000, 0, 12
        self.buf = bytearray([0])  # the byte before the start, which BYTEOUT reads as B

    def encode(self, contexts, cx, d):
        state, mps = contexts[cx] >> 1, contexts[cx] & 1
        qe = QE[state]
        self.a -= qe
        if d == mps:
            if self.a & 0x8000:
                self.c += qe
                return
            if self.a < qe:
                self.a = qe
            else:
                self.c += qe
            state = NMPS[state]
        else:
            if self.a < qe:
                self.c += qe
            else:
                self.a = qe
            if SWITCH[state]:
                mps = 1 - mps
            state = NLPS[state]
        contexts[cx] = (state << 1) | mps
        while True:
            self.a <<= 1
            self.c <<= 1
            self.ct -= 1
            if self.ct == 0:
                self.byte_out()
            if self.a & 0x8000:
                break

    def byte_out(self):
        if self.buf[-1] == 0xFF:
            self.buf.append(self.c >> 20)
            self.c &= 0xFFFFF
            self.ct = 7
        elif self.c < 0x8000000:
            self.buf.append((self.c >> 19) & 0xFF)
            self.c &= 0x7FFFF
            self.ct = 8
        else:
            self.buf[-1] += 1
            if self.buf[-1] == 0xFF:
                self.c &= 0x7FFFFFF
                self.buf.append(self.c >> 20)
                self.c &= 0xFFFFF
                self.ct = 7
            else:
                self.buf.append((self.c >> 19) & 0xFF)
                self.c &= 0x7FFFF
                self.ct = 8

    def flush(self):
        temp = self.c + self.a
        self.c |= 0xFFFF
        if self.c >= temp:
            self.c -= 0x8000
        self.c <<= self.ct
        self.byte_out()
        self.c <<= self.ct
        self.byte_out()
        if self.buf[-1] != 0xFF:
            self.buf.append(0xFF)
        self.buf.append(0xAC)
        if self.buf[0] != 0:
            raise SystemExit('the MQ encoder carried into the byte before its data')
        return bytes(self.buf[1:])


# The pixels of each generic template, bit 0 first (T.88 6.2.5.3, in the order jbig2dec builds the context), with
# 'A1'..'A4' for the adaptive pixels; and the context typical prediction codes SLTP in (6.2.5.7).
GENERIC = {
    0: [(-1, 0), (-2, 0), (-3, 0), (-4, 0), 'A1', (2, -1), (1, -1), (0, -1), (-1, -1), (-2, -1), 'A2', 'A3', (1, -2), (0, -2),
        (-1, -2), 'A4'],
    1: [(-1, 0), (-2, 0), (-3, 0), 'A1', (2, -1), (1, -1), (0, -1), (-1, -1), (-2, -1), (2, -2), (1, -2), (0, -2), (-1, -2)],
    2: [(-1, 0), (-2, 0), 'A1', (1, -1), (0, -1), (-1, -1), (-2, -1), (1, -2), (0, -2), (-1, -2)],
    3: [(-1, 0), (-2, 0), (-3, 0), (-4, 0), 'A1', (1, -1), (0, -1), (-1, -1), (-2, -1), (-3, -1)],
}
GENERIC_SLTP = {0: 0x9B25, 1: 0x0795, 2: 0x00E5, 3: 0x0195}
GENERIC_AT = {0: [(3, -1), (-3, -1), (2, -2), (-2, -2)], 1: [(3, -1)], 2: [(2, -1)], 3: [(2, -1)]}

# The refinement templates (6.3.5.3): pixels of the region being decoded, then of the reference, bit 0 first, with
# 'A1' and 'A2' for the adaptive pixels; and the SLTP context (6.3.5.6).
REFINEMENT = {
    0: ([(-1, 0), (1, -1), (0, -1), 'A1'], [(1, 1), (0, 1), (-1, 1), (1, 0), (0, 0), (-1, 0), (1, -1), (0, -1), 'A2']),
    1: ([(-1, 0), (1, -1), (0, -1), (-1, -1)], [(1, 1), (0, 1), (1, 0), (0, 0), (-1, 0), (0, -1)]),
}
REFINEMENT_SLTP = {0: 0x100, 1: 0x080}
PAD = 8


def padded(bits):
    out = np.zeros((bits.shape[0] + 2 * PAD, bits.shape[1] + 2 * PAD), dtype=np.uint8)
    out[PAD:-PAD, PAD:-PAD] = bits
    return out


def offsets(template, at):
    return [at[int(p[1]) - 1] if isinstance(p, str) else p for p in template]


def pixel(bits, x, y):
    """A pixel of bits, white outside it."""
    return int(bits[y, x]) if 0 <= y < bits.shape[0] and 0 <= x < bits.shape[1] else 0


def generic_into(coder, contexts, bits, template, at, skip=None):
    """The generic region procedure (6.2.5) run backwards without typical prediction, into a coder and contexts a symbol
    dictionary or a halftone's bitplanes share; a pixel set in skip is not coded and must be white."""
    pixels = offsets(GENERIC[template], at)
    height, width = bits.shape
    for y in range(height):
        for x in range(width):
            if skip is not None and skip[y, x]:
                continue
            cx = 0
            for bit, (dx, dy) in enumerate(pixels):
                cx |= pixel(bits, x + dx, y + dy) << bit
            coder.encode(contexts, cx, int(bits[y, x]))


def refinement_into(coder, contexts, bits, reference, dx, dy, template, at):
    """The refinement procedure (6.3.5) run backwards without typical prediction, the reference's pixel (x - dx, y - dy)
    in line with the region's (x, y), as a refined symbol has it (6.4.11, 6.5.8.2)."""
    current, of_reference = REFINEMENT[template]
    current, of_reference = offsets(current, at), offsets(of_reference, at)
    height, width = bits.shape
    for y in range(height):
        for x in range(width):
            cx = 0
            for bit, (ax, ay) in enumerate(current):
                cx |= pixel(bits, x + ax, y + ay) << bit
            for bit, (ax, ay) in enumerate(of_reference, start=len(current)):
                cx |= pixel(reference, x - dx + ax, y - dy + ay) << bit
            coder.encode(contexts, cx, int(bits[y, x]))
