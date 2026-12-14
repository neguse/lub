# tcsvm — IL から直接 bytecode を出す dev 実行系

TinyC# の IL (`IlExport`) を bytecode (`.tcsb`) にし、型付きの register VM で実行する。tcs の dev 実行系 (開発と hot reload) で、release は C (`tcs c`)。
設計は `docs/tcs/vm-design.md`、hot reload の契約は `docs/tcs/hot-reload-design.md`、C backend と共有する型記述子と版の間の移行の規則は `docs/tcs/object-model.md`。

| 場所 | 中身 |
|---|---|
| `src/tcs-vm/` | VM (C11)。`tcsvm.h` が API、`tcsvm_ops.h` が命令の一覧、`tcsvm_load.c` が読み込みと検査、`tcsvm_run.c` が interpreter、`tcsvm_rt.c` が string、容器の object の作成 (容器の形と操作は C の出力と共有する `src/tcs-runtime/containers`)、Sort、`tcsvm_lib.c` が runtime の関数 (`CALLR`)、`tcsvm_host.c` が host の関数と host 向けの API、`tcsvm_gc.c` が GC、`tcsvm_reload.c` が hot reload (`tvm_apply`)、`tcsvm_debug.c` が `--trace` の記録と検査の口、`tcsvm_main.c` が CLI |
| `src/tcs-vm/gen-ops.py` | `tcsvm_ops.h` から `src/tcs/VmBackend/Op.cs` を作る |
| `tests/tcs-vm/` | テストの入力。各ファイルの `Main` を VM で走らせ、`expected/` の stdout と比べる (C backend が動かせる入力は C の stdout とも) |
| `tests/lub-test/Tests/TcsVm.cs` | テスト (直下の入力、host / trace / inspect / profile / mixed / modules / watch の試験、loader の fuzz)。samples の 6 本と digest kernel は `tests/tcs-backends` の `SampleParityTests`。テストのランナーの `--name '^tcs\.vm\.'` で走る |

## 使い方

```bash
cmake -S src/tcs-vm -B build-tcs-vm -DCMAKE_BUILD_TYPE=Release && cmake --build build-tcs-vm --target tcsvm
scripts/tcs.sh vm your.cs -o out.tcsb
build-tcs-vm/tcsvm out.tcsb
```

`--entry Class` は `Main` を持つ class が複数あるときに選ぶ。性能の比較は `tests/tcs-perf/compare/`。

## hot reload

`tcs vm --reload-from` が旧版と新版から新版の module と reload の計画 (restart の理由。`docs/tcs/object-model.md` §6.1) を作り、`tvm_apply` がフレーム境界で当てる。
旧版の型、field、closure が新版のどれに当たるかは、VM が 2 つの module から求める (`docs/tcs/object-model.md` §6)。CLI では `--lib` の形で何フレーム目の後に当てるかを指定する。

```bash
scripts/tcs.sh vm --export 'Game.*' v1.cs -o v1.tcsb
scripts/tcs.sh vm --export 'Game.*' --reload-from v1.cs --plan v2.plan v2.cs -o v2.tcsb
build-tcs-vm/tcsvm --lib Game 4 --reload 2 v2.tcsb v2.plan v1.tcsb
```

restart が要る差分 (static の initializer の変更、型の削除、生きている lambda を消した等) は終了コード 3 で、理由を stderr に書く。
`tcs vm --watch` は編集ごとに reload の batch を標準出力に流し、`--reload-batch K BATCH` で当てられる (`docs/tcs/vm-design.md` §13.3)。
テストは `tests/tcs-backends` の `VmReloadTests` と `VmReloadCaseTests`、テストのランナーの `tcs.vm.watch`。

## 範囲

VM は C backend と同じ IL を受け、C と .NET との stdout の一致を差分のゲートで確かめる (`docs/tcs/vm-design.md` §16)。
VM が受けない IL は `tcs vm` が `... is not in the VM yet` で止める。

関数は entry、`--export` で選んだ関数、static initializer から到達するものだけを作る (TinySystem.Linq の特殊化を全部は作らない)。
GC は動かさない mark-sweep で、確保の地点 (frame を保存してから) とフレーム境界で回収する (`--gc-stress` は毎回回収して root の漏れを出力の違いで見つける)。
型記述子、layout、heap の walker は C backend と共有する (`docs/tcs/object-model.md`)。

## 読み込みの検査

`.tcsb` は読み込み時に検査する (`docs/tcs/vm-design.md` §9.4)。register の種類は関数の
中で固定なので、命令ごとに operand の種類表と照らす 1 pass で済む。field と配列の
命令は operand の register の型 (class / 配列) から field の種類と offset を確かめ、
field の番号を byte offset に書き換える。

```bash
dotnet run --project tests/lub-test -- --name tcs.vm.fuzz-loader --fuzz-count 3000 --fuzz-seed 1
```

テストのランナーの `tcs.vm.fuzz-loader` が、ASan と UBSan を付けた VM (`build-tcs-vm-asan/`) を作り、`tests/tcs-vm` の program の `.tcsb` を変異させて読ませる。CI は少ない数で回す。
