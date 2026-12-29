// Throwaway. Reads what Same.cs says and asks the evaluator of src/sdf.c about
// the same trees at the same points.
#include "ops.h"
#include "sdf.c" // src/sdf.c
#include <stdio.h>
int sn_mesh_from_grid(const float *g, int x, int y, int z, float c, float a,
                      float b, float d, SnMesh *m) {
  return 0;
}
void sn_mesh_free(SnMesh *m) {}
int main(void) {
  static char line[8192];
  static LubSdfNode nodes[64];
  static float params[64][16];
  char name[64] = "";
  int count = 0, shapes = 0, points = 0, bad = 0;
  double worst = 0, worst_material = 0, far = 0;
  SdfTree tree = {0};
  char err[256];
  double w = 0, wm = 0;
  int n = 0;
  static const float DEFAULT_MAT[SDF_MAT_N] = {0.8f, 0.8f, 0.8f, 0.0f, 0.8f};
  while (fgets(line, sizeof line, stdin)) {
    char *at = strstr(line, "shape "), *end = strstr(line, "end\n");
    if (!strncmp(line, "shape ", 6) || !strncmp(line, "end", 3)) {
      if (n) {
        printf("%-20s %4d points  distance off by at most %.2g  color and "
               "material %.2g%s\n",
               name, n, w, wm, w > 1e-4 || wm > 1e-3 ? "   <<<" : "");
        bad += w > 1e-4 || wm > 1e-3;
        shapes++;
        points += n;
        if (w > worst)
          worst = w;
        if (wm > worst_material)
          worst_material = wm;
      }
      if (tree.nodes)
        sdf_tree_free(&tree);
      count = 0;
      n = 0;
      w = wm = 0;
      sscanf(line, "shape %63s", name);
    } else if (!strncmp(line, "node ", 5)) {
      int used, k;
      LubSdfNode *q = &nodes[count];
      memset(q, 0, sizeof *q);
      char op[64];
      q->op = -1;
      sscanf(line, "node %63s %d %d %d%n", op, &q->a, &q->b, &k, &used);
      for (int i = 0; i < (int)(sizeof OPS / sizeof *OPS); ++i)
        if (!strcmp(OPS[i].name, op))
          q->op = OPS[i].op;
      char *s = line + used;
      for (int i = 0; i < k; ++i)
        params[count][i] = strtof(s, &s);
      q->params = params[count];
      q->params_count = k;
      count++;
    } else if (!strncmp(line, "at ", 3)) {
      if (!tree.nodes &&
          !sdf_tree_convert(nodes, count, count - 1, &tree, err, sizeof err)) {
        printf("%s: %s\n", name, err);
        return 1;
      }
      float v[9], m[5];
      sscanf(line, "at %f %f %f %f %f %f %f %f %f", v, v + 1, v + 2, v + 3,
             v + 4, v + 5, v + 6, v + 7, v + 8);
      float d =
          sdf_eval_mat(tree.nodes, tree.root, v[0], v[1], v[2], DEFAULT_MAT, m);
      n++;
      double e = fabs(d - v[3]);
      if (e > w)
        w = e;
      for (int i = 0; i < 5; ++i) {
        double c = fabs(m[i] - v[4 + i]);
        if (c > wm)
          wm = c;
      }
    }
  }
  printf("%d shapes, %d points, %d of the shapes differ. The worst distance "
         "%.3g, the worst color or material %.3g\n",
         shapes, points, bad, worst, worst_material);
  return bad;
}
