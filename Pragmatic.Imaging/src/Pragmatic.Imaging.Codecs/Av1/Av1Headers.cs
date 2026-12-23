// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The OBUs of an AV1 still picture with the reduced header (AV1 5.5 and 5.9): a sequence header, then one frame OBU
///     holding the key frame's header and its tiles in one tile group. 8-bit 4:2:0, full range, BT.601 matrix, sRGB
///     primaries and transfer; 64×64 superblocks, tiles spaced uniformly (<see cref="Av1TileLayout" />); the loop filter
///     at one level, and no CDEF, loop restoration, superres or film grain.
/// </summary>
internal static class Av1Headers
{
    private const int SequenceHeaderObu = 1;
    private const int FrameObu = 6;

    /// <summary>
    ///     The level the sequence header declares: 31, no level constraint, as rav1e writes it unless told otherwise. A
    ///     still picture has no rate to bound.
    /// </summary>
    public const int Level = 31;

    /// <summary>
    ///     The sequence header OBU, its header and size included: also the <c>av1C</c> record's configuration OBU. A
    ///     <paramref name="monochrome" /> one, for an alpha plane, declares one plane in full range and no colour
    ///     description, as AVIF asks of an alpha item (AV1 Image File Format 1.2, 4.1).
    /// </summary>
    public static byte[] SequenceHeader(int width, int height, bool monochrome = false)
    {
        var bits = new Av1BitWriter();
        bits.Bits(3, 0); // seq_profile: Main, 8-bit 4:2:0
        bits.Bit(true); // still_picture
        bits.Bit(true); // reduced_still_picture_header
        bits.Bits(5, Level); // seq_level_idx[0]
        var widthBits = SizeBits(width);
        var heightBits = SizeBits(height);
        bits.Bits(4, (uint)(widthBits - 1));
        bits.Bits(4, (uint)(heightBits - 1));
        bits.Bits(widthBits, (uint)(width - 1));
        bits.Bits(heightBits, (uint)(height - 1));
        bits.Bit(false); // use_128x128_superblock
        bits.Bit(false); // enable_filter_intra
        bits.Bit(false); // enable_intra_edge_filter
        bits.Bit(false); // enable_superres
        bits.Bit(false); // enable_cdef
        bits.Bit(false); // enable_restoration
        // color_config
        bits.Bit(false); // high_bitdepth
        bits.Bit(monochrome); // mono_chrome
        if (monochrome)
        {
            bits.Bit(false); // color_description_present_flag
            bits.Bit(true); // color_range: full
            // A monochrome color_config() ends here: no chroma position and no separate chroma quantizers.
            bits.Bit(false); // film_grain_params_present
            bits.TrailingBits();
            return Obu(SequenceHeaderObu, bits.Written);
        }

        bits.Bit(true); // color_description_present_flag
        bits.Bits(8, 1); // color_primaries: BT.709, those of sRGB
        bits.Bits(8, 13); // transfer_characteristics: sRGB
        bits.Bits(8, 6); // matrix_coefficients: BT.601
        bits.Bit(true); // color_range: full
        bits.Bits(2, 0); // chroma_sample_position: unknown
        bits.Bit(false); // separate_uv_delta_q
        bits.Bit(false); // film_grain_params_present
        bits.TrailingBits();
        return Obu(SequenceHeaderObu, bits.Written);
    }

    /// <summary>
    ///     The most bytes <see cref="WriteFramePrefix" /> writes: the OBU header and size, a header of 80 bits at most
    ///     besides the segments (eight times eight feature flags, and a 9-bit quantizer delta for each segment in use), and
    ///     the tile group's flag.
    /// </summary>
    public const int MostFramePrefix = 1 + 5 + ((80 + 64 + (8 * 9) + 7) / 8) + 1;

    /// <summary>
    ///     The frame OBU up to its tiles: the OBU header and size, then the key frame's uncompressed header, with the base
    ///     quantizer and segments of <paramref name="segmentation" />, <paramref name="filterLevel" /> for every plane and
    ///     direction of the loop filter and the tiles of <paramref name="layout" />, each but the last preceded by its size in
    ///     <paramref name="tileSizeBytes" /> bytes, then the tile group's header. <paramref name="tilesLength" /> is
    ///     everything after it: the tiles and their sizes. A <paramref name="monochrome" /> frame has no chroma quantizer
    ///     deltas and no chroma filter levels. Returns the bytes written.
    /// </summary>
    public static int WriteFramePrefix(
        Av1TileLayout layout, Av1Segmentation segmentation, int filterLevel, int tileSizeBytes, int tilesLength,
        Span<byte> destination, bool monochrome = false)
    {
        var header = FrameHeader(layout, segmentation, filterLevel, tileSizeBytes, monochrome);
        var written = WriteObuHeader(FrameObu, header.Length + tilesLength, destination);
        header.CopyTo(destination[written..]);
        return written + header.Length;
    }

    // The key frame's uncompressed header and the frame OBU's byte_alignment(), then the tile group's header: with more
    // than one tile, tile_start_and_end_present_flag (none: the group holds every tile) and its own byte_alignment().
    private static ReadOnlySpan<byte> FrameHeader(
        Av1TileLayout layout, Av1Segmentation segmentation, int filterLevel, int tileSizeBytes, bool monochrome)
    {
        var bits = new Av1BitWriter();
        bits.Bit(false); // disable_cdf_update
        bits.Bit(false); // allow_screen_content_tools
        bits.Bit(false); // render_and_frame_size_different
        TileInfo(bits, layout, tileSizeBytes);
        bits.Bits(8, (uint)segmentation.BaseQIndex); // base_q_idx
        bits.Bit(false); // DeltaQYDc: delta_coded
        if (!monochrome)
        {
            bits.Bit(false); // DeltaQUDc
            bits.Bit(false); // DeltaQUAc
        }

        bits.Bit(false); // using_qmatrix
        SegmentationParams(bits, segmentation);
        bits.Bit(false); // delta_q_present
        bits.Bits(6, (uint)filterLevel); // loop_filter_level[0]
        bits.Bits(6, (uint)filterLevel); // loop_filter_level[1]
        if (!monochrome && filterLevel > 0)
        {
            bits.Bits(6, (uint)filterLevel); // loop_filter_level[2]
            bits.Bits(6, (uint)filterLevel); // loop_filter_level[3]
        }

        bits.Bits(3, 0); // loop_filter_sharpness
        bits.Bit(false); // loop_filter_delta_enabled
        bits.Bit(true); // tx_mode_select: TX_MODE_SELECT, each intra block codes its transform's depth
        bits.Bit(true); // reduced_tx_set
        bits.ByteAlign(); // the frame OBU's byte_alignment()
        if (layout.Count > 1)
        {
            bits.Bit(false); // tile_start_and_end_present_flag
            bits.ByteAlign();
        }

        return bits.Written;
    }

    // segmentation_params() of a key frame, where the map and the data are always updated: for each of the eight segments,
    // each of the eight features' flag, only SEG_LVL_ALT_Q ever on, its quantizer delta in 9 bits two's complement (su(1+8)).
    private static void SegmentationParams(Av1BitWriter bits, Av1Segmentation segmentation)
    {
        bits.Bit(segmentation.Enabled); // segmentation_enabled
        if (!segmentation.Enabled)
            return;
        for (var segment = 0; segment < Av1Segmentation.MostSegments; segment++)
        {
            var used = segment < segmentation.Count;
            bits.Bit(used); // feature_enabled: SEG_LVL_ALT_Q
            if (used)
                bits.Bits(9, (uint)(segmentation.QIndex(segment) - segmentation.BaseQIndex) & 0x1FF); // feature_value
            for (var feature = 1; feature < 8; feature++)
                bits.Bit(false); // feature_enabled
        }
    }

    // tile_info() with uniform spacing: each log2 counted up from its minimum by ones, and stopped by a zero wherever
    // the maximum leaves room for another.
    private static void TileInfo(Av1BitWriter bits, Av1TileLayout layout, int tileSizeBytes)
    {
        bits.Bit(true); // uniform_tile_spacing_flag
        Increments(bits, layout.MinColsLog2, layout.ColsLog2, layout.MaxColsLog2); // increment_tile_cols_log2
        Increments(bits, layout.MinRowsLog2, layout.RowsLog2, layout.MaxRowsLog2); // increment_tile_rows_log2
        if (layout.ColsLog2 > 0 || layout.RowsLog2 > 0)
        {
            bits.Bits(layout.ColsLog2 + layout.RowsLog2, 0); // context_update_tile_id: the first tile
            bits.Bits(2, (uint)(tileSizeBytes - 1)); // tile_size_bytes_minus_1
        }
    }

    private static void Increments(Av1BitWriter bits, int least, int chosen, int most)
    {
        for (var log2 = least; log2 < chosen; log2++)
            bits.Bit(true);
        if (chosen < most)
            bits.Bit(false);
    }

    private static int SizeBits(int size) => Math.Max(1, 32 - BitOperations.LeadingZeroCount((uint)(size - 1)));

    private static byte[] Obu(int type, ReadOnlySpan<byte> payload)
    {
        Span<byte> header = stackalloc byte[6];
        var headerLength = WriteObuHeader(type, payload.Length, header);
        var obu = new byte[headerLength + payload.Length];
        header[..headerLength].CopyTo(obu);
        payload.CopyTo(obu.AsSpan(headerLength));
        return obu;
    }

    // The OBU header, no extension and obu_has_size_field set, then the size as leb128.
    private static int WriteObuHeader(int type, int payloadLength, Span<byte> destination)
    {
        destination[0] = (byte)((type << 3) | 0x02);
        var written = 1;
        var value = (uint)payloadLength;
        do
        {
            var b = (byte)(value & 0x7F);
            value >>= 7;
            destination[written++] = value != 0 ? (byte)(b | 0x80) : b;
        }
        while (value != 0);

        return written;
    }
}
