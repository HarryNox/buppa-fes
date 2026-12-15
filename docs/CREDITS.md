# Credits / 素材ライセンス

ゲームに入っている素材の一覧。フォントとエンジン以外は全てこのプロジェクトで自作したもの。

- プログラム（スクリプト・シェーダー・ツール・ブラウザ版のページ）：MIT License（[LICENSE](../LICENSE)）
- 自作の素材（モデル・テクスチャ・音・シーン・文書）：CC BY 4.0（範囲と理由、クレジットの書き方は [LICENSE-ASSETS.md](../LICENSE-ASSETS.md)）
- フォント：SIL Open Font License 1.1（下の「フォント」）
- Unity エンジンとパッケージ：Unity の規約（下の「エンジン・パッケージ」）

配布物（Windows・macOS の zip、ブラウザ版）には `LICENSE.txt`・`LICENSE-ASSETS.md`・この `CREDITS.md` と、`Licenses/` にフォントのライセンス全文を同梱する（`Tools/Release/build_release.py`）。

新しい素材を追加したら、必ずこの表に 1 行足すこと（ファイル・作者・入手元・ライセンス）。
ライセンスが不明な素材はリポジトリに入れない。

## 音

| ファイル | 作者 | 入手元 | ライセンス |
|---|---|---|---|
| `Assets/_Project/Audio/sfx_*.wav`（全 16 ファイル） | このプロジェクト | `Tools/Audio/generate_sfx.py` でサイン波とノイズから合成 | プロジェクト自作・CC BY 4.0（第三者の権利なし） |
| `Assets/_Project/Audio/Library/sfx_weapon_*.wav`・`sfx_shell_*.wav`・`sfx_explosion_*.wav`（武器 5 種・薬莢・爆発・武器箱の取得と時間切れ。一覧は `docs/audio-list.md`） | このプロジェクト | `AudioSource/build.py` で合成 | プロジェクト自作・CC BY 4.0（第三者の権利なし） |
| `Assets/_Project/Audio/Library/bgm_*.ogg`・`sfx_combo_step_*`・`sfx_jingle_kill_*`・`sfx_gauge_full_01`・`sfx_bomb_matsuri_01`・`sfx_fever_start_01`・`sfx_event_highscore_01`・`sfx_event_gameover_01`・`sfx_ui_*`（BGM 5 曲と祭り・リザルトの効果音。一覧は `docs/audio-list.md`） | このプロジェクト | `AudioSource/build.py` で合成 | プロジェクト自作・CC BY 4.0（第三者の権利なし） |

## 画像・テクスチャ

| ファイル | 作者 | 入手元 | ライセンス |
|---|---|---|---|
| `Assets/_Project/Textures/*.png` | このプロジェクト | `Assets/_Project/Scripts/Editor/AssetFactory.cs` で生成 | プロジェクト自作・CC BY 4.0 |
| `Assets/_Project/Textures/T_Ring.png`・`T_Sparkle.png`・`T_Beam.png`・`T_CrateBeam.png`（武器の演出・武器箱の光柱） | このプロジェクト | `Assets/_Project/Scripts/Editor/WeaponRigBuilder.cs` で生成 | プロジェクト自作・CC BY 4.0 |
| `Assets/_Project/Textures/T_UiRound.png`・`T_UiFade.png`（メニューの角丸パネルと下端のぼかし） | このプロジェクト | `Assets/_Project/Scripts/Editor/MenuSceneBuilder.cs` で生成 | プロジェクト自作・CC BY 4.0 |
| `Assets/_Project/Textures/T_FeverFrame.png`（フィーバー中の画面の縁の光） | このプロジェクト | `Assets/_Project/Scripts/Editor/FestivalSceneBuilder.cs` で生成 | プロジェクト自作・CC BY 4.0 |
| `Assets/_Project/Art/Arena/Textures/T_Arena_Palette.png`・`T_Arena_Palette_Emission.png`（アリーナの色と発光のパレット） | このプロジェクト | Blender の Python スクリプトで生成（`ArtSource/Arena/README.md`） | プロジェクト自作・CC BY 4.0 |
| `Assets/_Project/Textures/T_ArenaGroundGlow.png`（提灯と屋台の明かりが床に落ちる光だまり） | このプロジェクト | `Assets/_Project/Scripts/Editor/ArenaSceneBuilder.cs` がアリーナの発光面から計算して生成 | プロジェクト自作・CC BY 4.0 |

## モデル・メッシュ

| ファイル | 作者 | 入手元 | ライセンス |
|---|---|---|---|
| `Assets/_Project/Meshes/*.asset` | このプロジェクト | `AssetFactory.cs` で Unity 組み込みプリミティブを合成 | プロジェクト自作・CC BY 4.0 |
| `Assets/_Project/Art/Weapons/Weapon_*.fbx`（武器 5 種のビューモデル。パレット `T_BuppaPalette` を含む） | このプロジェクト | Blender の Python スクリプトで生成（`ArtSource/Characters/README.md`） | プロジェクト自作・CC BY 4.0 |
| `Assets/_Project/Art/Arena/Models/SM_Arena_Full.fbx`・`SM_Arena_Collision.fbx`・`Parts/*.fbx`（夜祭りの円形広場：屋台・提灯・やぐら・鳥居・夜空と遠景、当たり判定、配置マーカー） | このプロジェクト | Blender の Python スクリプトで生成（`ArtSource/Arena/README.md`） | プロジェクト自作・CC BY 4.0 |
| 武器箱（ギフトボックス） | このプロジェクト | `WeaponRigBuilder.cs` が Unity 組み込みプリミティブで組み立て | プロジェクト自作・CC BY 4.0 |

## フォント

| ファイル | 用途 | 作者 | 入手元 | ライセンス |
|---|---|---|---|---|
| `Assets/_Project/Fonts/MPLUSRounded1c-ExtraBold-Subset.ttf`（元は `Tools/Fonts/source/MPLUSRounded1c-ExtraBold.ttf`） | HUD・メニュー・リザルトの本文 | The Rounded M+ Project Authors（M PLUS Rounded 1c） | Google Fonts（github.com/google/fonts の `ofl/mplusrounded1c`） | SIL Open Font License 1.1（全文 `Assets/_Project/Fonts/OFL-MPLUSRounded1c.txt`） |
| `Assets/_Project/Fonts/DelaGothicOne-Subset.ttf`（元は `Tools/Fonts/source/DelaGothicOne-Regular.ttf`） | タイトルロゴ・見出し | The Dela Gothic One Project Authors | Google Fonts（github.com/google/fonts の `ofl/delagothicone`） | SIL Open Font License 1.1（全文 `Assets/_Project/Fonts/OFL-DelaGothicOne.txt`） |

どちらも予約フォント名（Reserved Font Name）はない。ゲームで使う文字だけを残したサブセット（`Tools/Fonts/subset_fonts.py` で作成。名前とライセンスの情報は残す）は OFL の「改変版」にあたり、同じ OFL で配布する。
UI の文字列を変えたら `python3 Tools/Fonts/subset_fonts.py` を実行し直す（足りない文字は EditMode テスト `JapaneseFontTests` が見つける）。
ブラウザ版の読み込み画面（WebGL テンプレート）も同じ 2 書体を使う。`Assets/WebGLTemplates/BuppaFes/TemplateData/fonts/*-Template.woff` は、ページ自身の文字（`index.html` の読み込み画面・案内・エラー文）だけに絞った同じ OFL のサブセットで、同じスクリプトが作る。ライセンス全文はビルドの `Licenses/` に同梱される。
ビルドには `BuildScript` が両方のライセンス文を同梱する（ゲームの横の `Licenses/`）。

## エンジン・パッケージ

Unity 6000.5.6f1、Universal Render Pipeline、Input System、Unity Test Framework、uGUI。
いずれも Unity Companion License / Unity の利用規約に従う。
