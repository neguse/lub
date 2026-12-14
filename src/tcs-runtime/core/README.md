# runtime/core

tcs2c の C runtime の本体。tcs VM も同じものを埋め込み、heap と GC として使う (`src/tcs-vm/tcsvm_heap.c`)。

tcs2c は生成 C の先頭にこの順で並べる: `tcs_prelude.h`、(runtime/math、utf8、fault、fmt、model、random、sort、containers)、`tcs_core.c`、`tcs_gc.c`、`tcs_collections.c`、`tcs_types.c`、`tcs_strings.c`、`tcs_lib.c`。
それぞれ単独では compile できない断片で、関数は埋め込んだ file の中の static。

`tcs_vmheap.c` は、この runtime を tcs VM の heap として渡す関数の表 (`TvmHeap`)。tcs VM と、tcs VM と混ぜて動かす module の生成 C (`tcs c --lib --vm-host`) が埋め込む。

埋め込む側が定義するもの:

- `tcs_gc_mark_statics` / `tcs_gc_forward_statics`: 自分の static が持つ参照を GC に渡す (tcs VM は static を root の口で渡すので、空)。
- `tcs_vmh_visit_statics`: `tcs_vmheap.c` を埋め込むとき。reload の張り替えのために、static が持つ参照の場所を渡す。
