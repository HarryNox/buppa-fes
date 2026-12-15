# 夜祭りの円形広場（アリーナ）アートソース

本番ステージのモデル一式を、Blender の Python スクリプトから生成する。手作業の編集は無く、スクリプトを流せば同じ物が出る。

## 再生成

リポジトリのルートで実行する（Blender 5.2、GUI は開かない）。

```sh
B=/Applications/Blender.app/Contents/MacOS/Blender
# 1. モデル・テクスチャ・arena.blend を生成（数秒）
$B -b --factory-startup -P ArtSource/Arena/build_arena.py
# 2. FBX を読み直して計測・検査（失敗すると終了コード 1）→ ArtSource/Arena/reports/measure_report.md
$B -b --factory-startup -P ArtSource/Arena/measure_arena.py
# 3. プレビュー画像（Eevee、1600×900・48 サンプルで十数秒）→ docs/art-preview/arena_*.png
$B -b --factory-startup -P ArtSource/Arena/render_previews.py -- --samples 48
```

| ファイル | 役割 |
|---|---|
| `arena_lib.py` | パレット（色表 → 256×256 テクスチャ）と、メッシュを組み立てる小さなビルダー |
| `arena_parts.py` | 屋台 6 種・提灯・やぐら・鳥居・門・のぼり・柵・木・遠景の家と五重塔 |
| `build_arena.py` | 配置（レイアウト定数はファイル冒頭）、FBX 書き出し、`arena.blend` 保存 |
| `measure_arena.py` | 書き出した FBX の再インポート検査（三角形数・マテリアル数・寸法・向き・中央の空き・地面の平坦さ・入口の数・FBX の軸と単位） |
| `render_previews.py` | Eevee のプレビュー。ライトはプレビュー専用で、FBX には入らない |
| `palette_map.json` | パレットの色名 → マス・UV・発光かどうか |
| `build_report.json` / `reports/` | 生成時と検査時の数値 |

## 出力（`Assets/_Project/Art/Arena/`）

- `Models/SM_Arena_Full.fbx`：配置済みのアリーナ全体。ルート `Arena` の下に
  - `Arena_Ground`（地面。半径 62 m までは完全に平ら、外側はなだらかに上がる）
  - `Arena_Sector_00`〜`07`（45° ごとの扇形に屋台・提灯・門・柵・木をまとめたもの。カリングが効く単位）
  - `Arena_OverheadLanterns`（広場の上空 6〜9 m に張った提灯の星形）
  - `Arena_Backdrop`（山並み 2 層・町の灯り・五重塔）、`Arena_Sky`（空のドーム・星・月）
  - マーカー（空オブジェクト、ルート直下）：`Marker_PlayerStart`（原点）、`Marker_Gate_XX_Main/Side`（入口 8 か所）、`Marker_Spawn_XX`（入口の外 46 m、通路の上）、`Marker_Yagura`。どれも Unity の forward（+Z）が広場の中心を向く
- `Models/SM_Arena_Collision.fbx`：当たり判定用（描画しない想定）。`COL_Ground`（半径 66 m の平面）、`COL_Props`（屋台・やぐら・柱・柵・幹の箱）、`COL_PlayerBoundary`（半径 33.2 m の閉じた環状の壁。入口から外へ出ないようにプレイヤーだけに当てる用。敵には当てない）
- `Models/Parts/*.fbx`：プレハブ用の個別パーツ。原点は接地面の中心、正面は Unity の +Z
  - 屋台：`SM_Stall_Takoyaki` / `Kingyo`（金魚すくい）/ `Shateki`（射的）/ `Kakigori` / `RingoAme` / `Omen`（お面）
  - 提灯：`SM_Lantern`（単体、吊り点が原点）、`SM_LanternRow_12m`（柱 3 本と提灯の列）、`SM_LanternPole`、`SM_LanternPole_Tall`、`SM_LanternStand`
  - `SM_Yagura`、`SM_Torii`、`SM_Entrance_Torii`（鳥居＋献灯）、`SM_Entrance_Arch`（電飾看板の門）、`SM_Nobori`、`SM_Fence_7m`
  - `SM_Tree_Round`、`SM_Tree_Cedar`、`SM_Bush`、`SM_Arena_Ground`、`SM_Arena_Backdrop`、`SM_Arena_SkyDome`
- `Textures/T_Arena_Palette.png`：色パレット（16 px のマス × 16×16。下 2 行は空のグラデーション）
- `Textures/T_Arena_Palette_Emission.png`：発光マスクだけ色があり、他は黒

## 座標と寸法

- 1 unit = 1 m、FBX は「FBX All」スケール＋Apply Transform（-Z Forward / Y Up）。Unity では Scale Factor 1・回転 0 で入る。
- Blender → Unity の対応：Blender (x, y, z) → Unity (−x, z, −y)。Blender で −Y を向いた正面が Unity の +Z を向く。
- 広場：半径 28 m までは何も置いていない平らな地面。屋台の前面は半径 30 m、入口（鳥居・門）は半径 31.1 m。
- 入口 8 か所：Unity の ±X・±Z 方向が鳥居（柱の内側 5.7 m）、斜め 4 方向が電飾の門（内側 5.3 m）。
- やぐらは外周（中心から 35 m）にあり、Unity ではプレイヤー開始位置の正面（+Z）からやや右に見える。
- 屋台は高さ 3.32 m（看板の上端）、幅 3.4 m（屋根を含めて 3.8 m）、奥行 2.2 m。

## Unity での推奨設定

- モデルの Import：Scale Factor 1、Convert Units オン、Normals = Import（フラットシェーディングのまま）、Generate Colliders はオフ（当たりは `SM_Arena_Collision` を MeshCollider で使う）、Read/Write オフ。
- テクスチャ：`T_Arena_Palette*` は sRGB、Compression = None、Filter = Point か Bilinear。マスは 16 px なので mipmap を付けても遠景まで色は混ざりにくい。
- マテリアル（FBX のスロット名）
  - `M_Arena_Palette`：URP Lit、Base Map = `T_Arena_Palette`、Smoothness 0.1 前後
  - `M_Arena_Emissive`：URP Lit、Base Map と Emission Map = `T_Arena_Palette`、Emission Color は白で HDR 強度 1.5〜3（Bloom 前提）
  - `M_Arena_Sky`：URP Unlit、Base Map = `T_Arena_Palette`。フォグを掛けない
  - さらに減らすなら、Sky 以外を 1 枚の Lit（Base = `T_Arena_Palette`、Emission Map = `T_Arena_Palette_Emission`）にまとめられる。UV は共通なので、どちらのやり方でも絵は同じ
- アリーナは Static（Batching Static）にする。メッシュ × マテリアルの組は最大 24 個で、カリング後はもっと少ない。
- 夜の見た目はアンビエントを紺（例 `#1A2050`）、発光は Bloom、地面の照り返しは少数のポイントライトかライトマップで足す。`render_previews.py` のライト配置（屋台の内側・提灯の列の下・入口）が目安になる。

## パレットの色を変えるとき

`arena_lib.py` の `OPAQUE` / `EMISSIVE` / `SKY` の 16 進値を変えて `build_arena.py` を流す。色の名前と並び順を変えなければ UV は変わらないので、テクスチャを差し替えるだけで済む。
