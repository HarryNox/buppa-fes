# Credits — 敵・武器モデル

外部素材は使っていない。モデル・テクスチャ・プレビュー画像はすべて、このリポジトリのスクリプトで一から生成した。

| ファイル | 作者 | 入手元 | ライセンス |
|---|---|---|---|
| `Assets/_Project/Art/Enemies/*.fbx`（敵 4 種・破片 4 セット） | このプロジェクト | `ArtSource/Characters/enemies.py` で Blender のプリミティブ演算から生成 | プロジェクト自作（第三者の権利なし） |
| `Assets/_Project/Art/Weapons/*.fbx`（武器 5 種） | このプロジェクト | `ArtSource/Characters/weapons.py` で生成 | プロジェクト自作 |
| `Assets/_Project/Art/{Enemies,Weapons}/Textures/T_BuppaPalette*.png` | このプロジェクト | `ArtSource/Characters/palette.py` で色定義から書き出し | プロジェクト自作 |
| `ArtSource/Characters/blend/*.blend` | このプロジェクト | `ArtSource/Characters/build_all.py` の出力 | プロジェクト自作 |
| `docs/art-preview/enemy_*.png`, `weapon_*.png` | このプロジェクト | `ArtSource/Characters/render_previews.py` で描画（Blender EEVEE） | プロジェクト自作 |

- 使ったツール：Blender 5.2（GPL。ツールで作った成果物にはライセンスが及ばない）。
- プレビュー画像のラベル文字は Blender 同梱のフォント（Blender の既定フォント）で描いた。画像は資料用で、ゲームには入らない。
- 意匠（きつね面・天狗面・鬼面・獅子頭・三つ巴・山車・提灯・手筒花火など）は日本の祭りの伝統的なモチーフで、特定の作品やキャラクターを写したものではない。
