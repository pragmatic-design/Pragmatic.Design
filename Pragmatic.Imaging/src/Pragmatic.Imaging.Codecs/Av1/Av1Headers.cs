// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The OBUs of an AV1 still picture with the reduced header (AV1 5.5 and 5.9): a sequence header, then one frame OBU
///     holding the key frame's header and its tiles in one tile group. 8-bit 4:2:0, full range, BT.601 matrix, sRGB
///     primaries and transfer; 64×64 superblocks, tiles spaced uniformly (<see cref="Av1TileLayout" />); the intra edge
///     filter, the loop filter at one level, CDEF (<see cref="Av1CdefSearch" />) and loop restoration
///     (<see cref="Av1RestorationSearch" />); no superres or film grain.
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
        bits.Bit(true); // enable_intra_edge_filter
        bits.Bit(false); // enable_superres
        bits.Bit(true); // enable_cdef
        bits.Bit(true); // enable_restoration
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
    ///     besides the segments (eight times eight feature flags, and a 9-bit quantizer delta for each segment in use) and
    ///     the CDEF (damping and bits, then eight presets of 12 bits) and the loop restoration (each plane's type in 2 bits,
    ///     then 3 bits of unit sizes), and the tile group's flag.
    /// </summary>
    public const int MostFramePrefix =
        1 + 5 + ((80 + 64 + (8 * 9) + 4 + (Av1CdefSearch.MostPresets * 12) + (3 * 2) + 3 + 7) / 8) + 1;

    /// <summary>
    ///     The frame OBU up to its tiles: the OBU header and size, then the key frame's uncompressed header, with the base
    ///     quantizer and segments of <paramref name="segmentation" />, <paramref name="filterLevel" /> for every plane and
    ///     direction of the loop filter, the presets of <paramref name="cdef" />, the restoration types and unit sizes of
    ///     <paramref name="restoration" /> and the tiles of <paramref name="layout" />, each but the last preceded by its size
    ///     in <paramref name="tileSizeBytes" /> bytes, then the tile group's header. <paramref name="tilesLength" /> is
    ///     everything after it: the tiles and their sizes. A <paramref name="monochrome" /> frame has no chroma quantizer
    ///     deltas, no chroma filter levels, no chroma CDEF strengths and no chroma restoration. Returns the bytes written.
    /// </summary>
    public static int WriteFramePrefix(
        Av1TileLayout layout, Av1Segmentation segmentation, int filterLevel, Av1CdefSearch cdef,
        Av1RestorationSearch restoration, int tileSizeBytes, int tilesLength, Span<byte> destination, bool monochrome = false)
    {
        var header = FrameHeader(layout, segmentation, filterLevel, cdef, restoration, tileSizeBytes, monochrome);
        var written = WriteObuHeader(FrameObu, header.Length + tilesLength, destination);
        header.CopyTo(destination[written..]);
        return written + header.Length;
    }

    // The key frame's uncompressed header and the frame OBU's byte_alignment(), then the tile group's header: with more
    // than one tile, tile_start_and_end_present_flag (none: the group holds every tile) and its own byte_alignment().
    private static ReadOnlySpan<byte> FrameHeader(
        Av1TileLayout layout, Av1Segmentation segmentation, int filterLevel, Av1CdefSearch cdef,
        Av1RestorationSearch restoration, int tileSizeBytes, bool monochrome)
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
        CdefParams(bits, cdef, monochrome);
        LrParams(bits, restoration, monochrome);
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

    // cdef_params(): the damping, the count of presets as bits, then each preset's luma primary and secondary strength
    // and, with chroma, the same for chroma. A secondary strength of 4 is coded as 3.
    private static void CdefParams(Av1BitWriter bits, Av1CdefSearch cdef, bool monochrome)
    {
        bits.Bits(2, (uint)(cdef.Damping - 3)); // cdef_damping_minus_3
        bits.Bits(2, (uint)cdef.Bits); // cdef_bits
        for (var i = 0; i < 1 << cdef.Bits; i++)
        {
            bits.Bits(4, (uint)(cdef.LumaStrengths[i] >> 2)); // cdef_y_pri_strength
            bits.Bits(2, (uint)(cdef.LumaStrengths[i] & 3)); // cdef_y_sec_strength
            if (monochrome)
                continue;
            bits.Bits(4, (uint)(cdef.ChromaStrengths[i] >> 2)); // cdef_uv_pri_strength
            bits.Bits(2, (uint)(cdef.ChromaStrengths[i] & 3)); // cdef_uv_sec_strength
        }
    }

    // lr_params(): each plane's type as Remap_Lr_Type codes it (none 0, switchable 1, Wiener 2, self-guided 3); then, when
    // a plane is restored, the luma unit size above 64 (lr_unit_shift, lr_unit_extra_shift) and, when a chroma plane is,
    // whether the chroma units are halved (lr_uv_shift).
    private static void LrParams(Av1BitWriter bits, Av1RestorationSearch restoration, bool monochrome)
    {
        var planes = monochrome ? 1 : 3;
        for (var plane = 0; plane < planes; plane++)
        {
            var code = restoration.Type(plane) switch
            {
                Av1RestorationSearch.FrameSwitchable => 1u,
                Av1RestorationSearch.FrameWiener => 2u,
                Av1RestorationSearch.FrameSelfGuided => 3u,
                _ => 0u,
            };
            bits.Bits(2, code); // lr_type
        }

        if (!restoration.Restores)
            return;
        var size = restoration.UnitSize(0);
        bits.Bit(size > 64); // lr_unit_shift
        if (size > 64)
            bits.Bit(size > 128); // lr_unit_extra_shift
        if (restoration.RestoresChroma)
            bits.Bit(restoration.UnitSize(1) < size); // lr_uv_shift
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
