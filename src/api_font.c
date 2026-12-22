// C API of Font. Wraps the pure functions of src/font.c.
#include "api_internal.h"
#include "font.h"
#include <string.h>

static void bitmap_free(void *bytes) {
  font_glyph_bitmap_free((unsigned char *)bytes);
}

static bool font_data(App *app, const LubByteSource *font, const char *fn,
                      const uint8_t **data, size_t *size) {
  int32_t count;
  if (!lub_api_source(app, font, data, &count))
    return false;
  if (count <= 0)
    lub_api_fail(app, "%s: the font is empty", fn);
  *size = (size_t)count;
  return count > 0;
}

LubStatus lub_font_metrics(LubContext *ctx, const LubByteSource *font,
                           LubFontMetrics *out) {
  App *app = lub_api_app(ctx);
  const uint8_t *data;
  size_t size;
  if (!font_data(app, font, "font_metrics", &data, &size))
    return LUB_ERROR;
  if (!font_metrics_get(data, size, &out->ascent, &out->descent,
                        &out->line_gap))
    return lub_api_fail(app, "font: invalid font data");
  return LUB_OK;
}

LubStatus lub_font_glyph(LubContext *ctx, const LubByteSource *font,
                         int32_t codepoint, float px, LubGlyphBitmap *out) {
  App *app = lub_api_app(ctx);
  const uint8_t *data;
  size_t size;
  if (!font_data(app, font, "font_glyph", &data, &size))
    return LUB_ERROR;
  if (!(px > 0.0f) || px > 4096.0f)
    return lub_api_fail(app, "font_glyph: px must be above 0, up to 4096");
  int w = 0, h = 0, xo = 0, yo = 0;
  float advance = 0;
  unsigned char *bytes = NULL;
  int r = font_glyph_bitmap(data, size, codepoint, px, &w, &h, &xo, &yo,
                            &advance, &bytes);
  if (r < 0)
    return lub_api_fail(app, "font: invalid font data");
  if (r == 0)
    return LUB_NONE;
  if (bytes)
    app_frame_garbage_push_fn(app, bytes, bitmap_free);
  else
    w = h = 0;
  *out = (LubGlyphBitmap){w, h, xo, yo, advance, bytes, w * h};
  return LUB_OK;
}

LubStatus lub_font_glyph_mesh(LubContext *ctx, const LubByteSource *font,
                              int32_t codepoint, float tolerance,
                              LubGlyphMesh *out) {
  App *app = lub_api_app(ctx);
  const uint8_t *data;
  size_t size;
  if (!font_data(app, font, "font_glyph_mesh", &data, &size))
    return LUB_ERROR;
  if (!(tolerance > 0))
    return lub_api_fail(app, "font_glyph_mesh: tolerance must be > 0");
  char err[256];
  SnMesh mesh = {0};
  int r = font_glyph_mesh_build(data, size, codepoint, tolerance, &mesh,
                                &out->advance, err, sizeof(err));
  if (r < 0)
    return lub_api_fail(app, "%s", err);
  if (r == 0)
    return LUB_NONE;
  api_mesh_take(app, &mesh, &out->mesh);
  return LUB_OK;
}

LubStatus lub_font_kern(LubContext *ctx, const LubByteSource *font,
                        int32_t left, int32_t right, float *out) {
  App *app = lub_api_app(ctx);
  const uint8_t *data;
  size_t size;
  if (!font_data(app, font, "font_kern", &data, &size))
    return LUB_ERROR;
  if (!font_kern_get(data, size, left, right, out))
    return lub_api_fail(app, "font: invalid font data");
  return LUB_OK;
}
