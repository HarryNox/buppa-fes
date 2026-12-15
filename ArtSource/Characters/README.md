# 敵・武器モデル（ArtSource/Characters）

ぶっぱフェスの敵ロボット 4 種・破片 4 セット・一人称視点の武器 5 種を、Blender（5.2）の Python スクリプトで生成する。
手作業の工程はない。ここにあるスクリプトだけで、FBX・テクスチャ・.blend・プレビュー画像をすべて作り直せる。

## 作り直す

```sh
# プロジェクト直下で。重いので tako queue 経由で走らせる（ビルド → 検査 → プレビュー、3〜5 分）
tako queue --label "buppa art" sh ArtSource/Characters/make_all.sh

# 個別に
B=/Applications/Blender.app/Contents/MacOS/Blender
$B -b --factory-startup -P ArtSource/Characters/build_all.py -- [--only Zako,Shotgun]   # FBX・.blend・テクスチャ
$B -b --factory-startup -P ArtSource/Characters/verify.py                               # FBX を読み戻して検査
python3 ArtSource/Characters/fbx_inspect.py                                            # FBX をバイナリのまま検査（Unity が受け取る値）
$B -b --factory-startup -P ArtSource/Characters/render_previews.py -- [--only enemy_zako] [--pct 40]
$B -b --factory-startup -P ArtSource/Characters/check_counts.py                         # ファイルを書かずに三角形数だけ
```

| ファイル | 役割 |
|---|---|
| `palette.py` | パレット（8x8 マス・256px）の色定義と PNG 書き出し。色違いパレットもここ |
| `meshkit.py` | ローポリ部品の道具箱（ゲーム座標で書き、Blender 座標へ変換。面の向きの自動修正、パレット UV） |
| `enemies.py` | 敵 4 種と破片セットの形 |
| `weapons.py` | 武器 5 種の形 |
| `common.py` | シーン初期化、マテリアル、FBX 書き出し設定 |
| `build_all.py` | 全アセットを組み立てて書き出す。三角形の上限を超えたら失敗で終わる |
| `verify.py` / `fbx_inspect.py` | 書き出した FBX の検査（結果は `verify_report.json` / `fbx_inspect_report.json`） |
| `render_previews.py` | `docs/art-preview/` のプレビュー画像 |
| `build_report.json` | 部品ごとの三角形数・ピボット（ゲーム座標）・親 |
| `palette.json` | 色名 → マス位置・UV・発光するか |
| `blend/*.blend` | 生成結果の .blend（確認用。正はスクリプト） |

## 納品物（Assets/_Project/Art/）

```
Enemies/Enemy_Zako.fbx  Enemy_Dash.fbx  Enemy_Deka.fbx  Enemy_Boss.fbx
Enemies/Enemy_Zako_Debris.fbx  Enemy_Dash_Debris.fbx  Enemy_Deka_Debris.fbx  Enemy_Boss_Debris.fbx
Enemies/Textures/T_BuppaPalette.png  T_BuppaPalette_Emission.png
Enemies/Textures/T_BuppaPalette_VarPink.png  _VarCyan.png  _VarLime.png   （ザコの色違い）
Weapons/Weapon_MachineGun.fbx  Weapon_Shotgun.fbx  Weapon_Rocket.fbx  Weapon_Laser.fbx  Weapon_Hanabi.fbx
Weapons/Textures/T_BuppaPalette.png  T_BuppaPalette_Emission.png   （敵と同じ画像）
```

## 座標・向き・スケール

- 1 unit = 1 m。FBX は UnitScaleFactor 100（= 1 m）で書くので、Unity の File Scale は 1、変換後の Transform の Scale も 1。
- 書き出し設定：Forward -Z / Up Y / Apply Scalings = FBX All / メッシュと空オブジェクトのみ（ライト・カメラなし）。
  Unity に入れると**全ノードの回転が 0・スケール 1 のまま、+Z が正面・+Y が上**になる（`fbx_inspect.py` で全ファイル確認済み）。
- 「Apply Transform」について：Blender 5.2 の FBX 出力でこれ（bake_space_transform）を使うと、2 段目以下の子
  （Body の子の Head など）が誤った親空間で計算され、90° の回転と位置ずれが残る（実測で確認）。
  そこで `common._bake_axes_into_hierarchy` で同じ結果を作っている：根以外の位置とメッシュを FBX の軸へ回しておき、
  根に逆回転を付けて書き出し時の軸変換と打ち消す。結果は Apply Transform が狙う状態（回転 0・正しい向き）そのもの。
- 敵の根は足元中心（y = 0）。武器の根は**右手で握るグリップの中心**で、銃身は +Z を向く。
- 面はすべて三角形・フラット（法線は面ごと）。ボーンなし。

## 敵の部品とピボット

部品は関節の位置にピボットを置いた別オブジェクト。回転は全部 0 なので、Unity 側で `localRotation` を足すだけで動かせる。

| 敵 | 高さ | 部品（親 → 子）と、回すときの軸の目安 |
|---|---|---|
| ザコ `Enemy_Zako` | 1.22 m | `Body`（腰）→ `Head`（首）・`Arm_L/R`（肩, x 軸で振る）・`Leg_L/R`（股関節, x 軸）・`Key`（背中のゼンマイ, z 軸で回す）。`Arm_R` → `Pinwheel`（風車, z 軸で回す） |
| ダッシュ `Enemy_Dash` | 1.28 m（全長 1.67 m） | `Wheel`（車軸, x 軸で回す）、`Body`（車軸。前後に揺らす）→ `Head`（首）・`Arm_L/R`（肩） |
| デカブツ `Enemy_Deka` | 2.66 m（導火線の火花まで。樽の頭の上端は 2.46 m） | `Body`（腰）→ `Head`（首）・`Arm_L/R`（肩, ばちを振る）・`Leg_L/R`（股関節） |
| ボス `Enemy_Boss` | 7.98 m（幅 7.4 m・奥行 7.3 m） | `Base`（台の中心）→ `Wheel_FL/FR/RL/RR`（車軸, x 軸）・`Body`（台の上面。左右に揺らす）→ `Head`（獅子頭の首）→ `Jaw`（あごの蝶番, x 軸で開く）、`Body` → `Arm_L/R`（肩）→ `Forearm_L/R`（肘。L = 大うちわ、R = 大木槌） |

ピボットの位置は `build_report.json`、図は `docs/art-preview/enemy_*_parts.png`（正面・側面、黄色の印がピボット）。

### 破片（`Enemy_*_Debris.fbx`）

各セットは根 `Debris_<種類>` の下に 5〜6 個の小片。小片のピボットは自身の中心で、**元の体のおおよその位置**に置いてある。
敵の位置・向きにそのまま置いてから外向きに速度を与えると、体から弾け飛んだように見える。

| セット | 小片 |
|---|---|
| Zako | MaskShard（面のかけら）, Gear, Panel（法被。色違いパレットが効く）, Spring, Key |
| Dash | NoseTip（天狗の鼻）, TireChunk, Fender, Rocket, Gear |
| Deka | Stave（胴の板）, DrumheadShard（光る巴つき）, Rope, Hoop, Bachi, Gear |
| Boss | Beam, RoofTile, Lantern（光る提灯）, Spoke, Ornament（金の歯車）, FanShard |

## 武器

| 武器 | 内容 | 動く部品（ピボット） |
|---|---|---|
| `Weapon_MachineGun` | 射的のコルク銃風ガトリング。オレンジの機関部、ドロップ缶の弾倉、提灯の照星、お守り | `Barrels`（6 連銃身, z 軸で回す） |
| `Weapon_Shotgun` | 紅白の二連銃身のポンプ銃。色とりどりのシェル、金魚のチャーム | `Pump`（前後にスライド） |
| `Weapon_Rocket` | 打ち上げ花火の大筒。紅白・金の帯と藁縄、提灯の照準 | `Rocket`（装填中の花火ロケット。撃ったら隠す） |
| `Weapon_Laser` | 屋台のおもちゃ光線銃。回るネオンの輪、水ヨーヨー | `Coils`（ネオン輪, z 軸で回す） |
| `Weapon_Hanabi` | 手筒花火の竹筒。口の中で光る火の粉、花火玉 3 発の回転弾倉、赤い房 | `ShellDrum`（z 軸で 120° ずつ回す） |

- 空オブジェクト `Muzzle`：銃口の中心。+Z が弾の向き。
- 空オブジェクト `Eject`：右側面の排出口（ロケットは排気口、レーザーは排熱口、花火砲は燃えかすの口）。+X が排出方向。
- 画面右下に置くとカメラからは左側面と上面が主に見えるので、飾り（的のシール・シェル・提灯の照準など）はそちらに寄せてある。
  プレビュー（`weapon_*_fpv.png`）では目の高さ 1.7 m・垂直画角 60° で、グリップを目から（右 0.21, 下 0.27, 前 0.52）m 前後に置いている。

## パレットと発光

- `T_BuppaPalette.png`（256x256、8x8 マス、1 マス 32px）。各面の UV はマスの中心付近に収めてあるので、ミップマップを効かせても色がにじまない。
- 行 0 = 提灯の赤・橙、行 1 = ネオンピンク系、行 2 = シアン・青、行 3 = 緑・木・縄、行 4 = 無彩色・金属、
  **行 5〜6 = 発光色**（`GLOW_*`。提灯・目・ネオン・火の粉）、行 7 = 色違い用マス（`VAR_MAIN` / `VAR_SUB`）と予備。
- `T_BuppaPalette_Emission.png` は発光マスだけに色が入り、他は黒。
- マテリアルはどのモデルも **1 つ**（`M_BuppaPalette`）。
- 色違い：`T_BuppaPalette_Var{Pink,Cyan,Lime}.png` は `VAR_MAIN`（法被）と `VAR_SUB`（裾）の 2 マスだけを差し替えたもの。
  ザコ（と破片の Panel）だけがこのマスを使うので、テクスチャを差し替えたマテリアルを 4 つ作れば M0 と同じ 4 色の色違いになる。

### Unity での推奨設定

- モデル：Scale Factor 1 / Convert Units オン / Bake Axis Conversion オフ / Normals = Import / Mesh Compression オフ。
- テクスチャ：sRGB、Wrap = Clamp、Filter = Bilinear（くっきりさせたいなら Point）、Mipmap オン、Compression は High Quality（または None）。
- マテリアル（URP Lit）：Base Map = `T_BuppaPalette`、Emission オン・Emission Map = `T_BuppaPalette_Emission`・Emission Color = 白 × 2〜4（HDR）。
  Smoothness 0.4 前後。ポストのブルームを入れると提灯や目が夜祭りらしく光る。
- 被弾の白フラッシュは、今の `EnemySystem` と同じく全部品のマテリアルを白い発光マテリアルに差し替える方式でそのまま使える。

## 三角形数（上限）

`build_all.py` が上限を超えたら失敗で終わる。最新の値は `build_report.json`、`verify_report.json`。

| アセット | 上限 |
|---|---|
| ザコ | 600 |
| ダッシュ | 800 |
| デカブツ | 2000 |
| ボス | 15000 |
| 各武器 | 3000 |
| 破片セット（自主基準） | Zako/Dash 250・Deka 500・Boss 1200 |
