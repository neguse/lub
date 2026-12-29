# Throwaway, not for a commit of what it changes. count-patch.py <checkout>: adds to the Vulkan backend a count of how often the shaders of every pass ran.
# Build after it, keep the lub, and take the change back (git checkout src/backend_vulkan.c). The lub writes the counts of the frame that LUB_COUNT names
# as lines "counts: pass ..." four frames later.
import sys
p=sys.argv[1]+'/src/backend_vulkan.c'; s=open(p).read()
def rep(a,b,n=1):
    global s
    assert s.count(a)==n, (s.count(a), a[:70]); s=s.replace(a,b)
rep('''static void vkb_end_rendering(void) {
  if (g.dynamic_rendering)''','''// COUNT-HACK
static VkQueryPool cnt_pool;
static bool cnt_on, cnt_open;
static uint32_t cnt_n;
static int cnt_pass_no, cnt_pass_of[64];
static int64_t cnt_target = -1;

static void vkb_end_rendering(void) {
  if (cnt_open) {
    vkCmdEndQuery(g.frames[g.slot].cmd, cnt_pool, cnt_n++);
    cnt_open = false;
  }
  if (g.dynamic_rendering)''')
rep('''static bool vkb_begin_rendering(bool resume) {
  if (!g.dynamic_rendering)
    return vkb_begin_render_pass(resume);''','''static bool vkb_begin_rendering_inner(bool resume);
static bool vkb_begin_rendering(bool resume) {
  bool ok = vkb_begin_rendering_inner(resume);
  if (ok && cnt_on && cnt_n < 64) {
    cnt_pass_of[cnt_n] = cnt_pass_no;
    vkCmdBeginQuery(g.frames[g.slot].cmd, cnt_pool, cnt_n, 0);
    cnt_open = true;
  }
  return ok;
}
static bool vkb_begin_rendering_inner(bool resume) {
  if (!g.dynamic_rendering)
    return vkb_begin_render_pass(resume);''')
rep('''      .fragmentStoresAndAtomics = supported.fragmentStoresAndAtomics,
  };''','''      .fragmentStoresAndAtomics = supported.fragmentStoresAndAtomics,
      .pipelineStatisticsQuery =
          supported.pipelineStatisticsQuery && SDL_getenv("LUB_COUNT"),
  };''')
rep('''  if (g.ts_mask && g.ts_period > 0) {
    VkQueryPoolCreateInfo qci = {''','''  if (SDL_getenv("LUB_COUNT")) {
    VkQueryPoolCreateInfo cci = {
        .sType = VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO,
        .queryType = VK_QUERY_TYPE_PIPELINE_STATISTICS,
        .queryCount = 64,
        .pipelineStatistics =
            VK_QUERY_PIPELINE_STATISTIC_INPUT_ASSEMBLY_VERTICES_BIT |
            VK_QUERY_PIPELINE_STATISTIC_VERTEX_SHADER_INVOCATIONS_BIT |
            VK_QUERY_PIPELINE_STATISTIC_CLIPPING_PRIMITIVES_BIT |
            VK_QUERY_PIPELINE_STATISTIC_FRAGMENT_SHADER_INVOCATIONS_BIT,
    };
    cnt_target = SDL_atoi(SDL_getenv("LUB_COUNT"));
    if (vkCreateQueryPool(g.device, &cci, NULL, &cnt_pool) != VK_SUCCESS)
      cnt_pool = VK_NULL_HANDLE;
  }
  if (g.ts_mask && g.ts_period > 0) {
    VkQueryPoolCreateInfo qci = {''')
rep('''  f->ts_frame = proc->frame_index;''','''  f->ts_frame = proc->frame_index;
  if (cnt_pool && (int64_t)proc->frame_index == cnt_target + 4) {
    for (uint32_t i = 0; i < cnt_n; i++) {
      uint64_t v[4] = {0};
      vkGetQueryPoolResults(g.device, cnt_pool, i, 1, sizeof v, v, sizeof v,
                            VK_QUERY_RESULT_64_BIT | VK_QUERY_RESULT_WAIT_BIT);
      SDL_Log("counts: pass %d vertices %llu corner_runs %llu triangles %llu "
              "pixel_runs %llu",
              cnt_pass_of[i], (unsigned long long)v[0],
              (unsigned long long)v[1], (unsigned long long)v[2],
              (unsigned long long)v[3]);
    }
  }
  cnt_on = cnt_pool && (int64_t)proc->frame_index == cnt_target;
  if (cnt_on) {
    vkCmdResetQueryPool(f->cmd, cnt_pool, 0, 64);
    cnt_n = 0;
    cnt_pass_no = 0;
  }''')
rep('''static void vkb_begin_pass(Process *proc, const PassBeginDesc *d) {
  (void)proc;
  if (!g.recording)
    return;''','''static void vkb_begin_pass(Process *proc, const PassBeginDesc *d) {
  (void)proc;
  if (!g.recording)
    return;
  cnt_pass_no++;''')
open(p,'w').write(s)
