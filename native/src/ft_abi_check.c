#include <stddef.h>
#include <stdio.h>
#include <ft2build.h>
#include FT_FREETYPE_H

_Static_assert(offsetof(FT_FaceRec, glyph) == 152, "FT_FaceRec::glyph offset mismatch vs n\\NW.cs (152)");

int ft_abi_report(int* out_glyph_off, int* out_slot_size, int* out_adv_off, int* out_bmp_off, int* out_left_off, int* out_top_off) {
    if (out_glyph_off) *out_glyph_off = (int)offsetof(FT_FaceRec, glyph);
    if (out_slot_size) *out_slot_size = (int)sizeof(FT_GlyphSlotRec);
    if (out_adv_off) *out_adv_off = (int)offsetof(FT_GlyphSlotRec, advance);
    if (out_bmp_off) *out_bmp_off = (int)offsetof(FT_GlyphSlotRec, bitmap);
    if (out_left_off) *out_left_off = (int)offsetof(FT_GlyphSlotRec, bitmap_left);
    if (out_top_off) *out_top_off = (int)offsetof(FT_GlyphSlotRec, bitmap_top);
    return 0;
}
