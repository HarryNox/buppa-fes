# Credits: 夜祭りの円形広場（アリーナ）

外部素材は使っていない。モデル・テクスチャはすべて、このリポジトリのスクリプトで一から生成している。

| ファイル | 作者 | 入手元 | ライセンス |
|---|---|---|---|
| `Assets/_Project/Art/Arena/Models/*.fbx`、`Models/Parts/*.fbx` | このプロジェクト | `ArtSource/Arena/build_arena.py`（Blender の Python で頂点を直接組み立てる） | プロジェクト自作（第三者の権利なし） |
| `Assets/_Project/Art/Arena/Textures/T_Arena_Palette.png`、`T_Arena_Palette_Emission.png` | このプロジェクト | `ArtSource/Arena/arena_lib.py` の色表から生成 | プロジェクト自作 |
| `ArtSource/Arena/arena.blend` | このプロジェクト | `build_arena.py` の出力 | プロジェクト自作 |
| `docs/art-preview/arena_*.png` | このプロジェクト | `ArtSource/Arena/render_previews.py`（Blender Eevee でレンダー） | プロジェクト自作 |

- フォントは使っていない。屋台の看板は文字ではなく、図形のアイコン（たこ・金魚・的・かき氷・りんご飴・きつね面）で描いている。
- 鳥居・やぐら・提灯などは一般的な形を参考にした独自モデルで、特定の作品・実在の施設の再現ではない。
- 使ったソフトは Blender 5.2（GPL）。生成物には Blender のライセンスは及ばない。
