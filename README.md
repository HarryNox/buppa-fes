# ぶっぱフェス (BUPPA FES)

**「考えるな、撃て。」**

夜祭りの広場に、ロボットの群れが四方から押し寄せてくる。
弾は無限、リロードなし、ゆるい自動照準つき。立ち回りも作戦もいらない。敵が多いほうを向いて、押しっぱなしで撃ちまくるだけ。
倒すほどコンボが伸びてフィーバー、ゲージが満タンになったら祭り爆弾で画面ごと一掃。1 プレイ 5 分前後の、スカッとする 1 人用 FPS。

![タイトル画面](docs/screenshots/m3_aspect_16x9_title.png)

## ▶ ブラウザで遊ぶ

**<https://harrynox.github.io/buppa-fes/>**

インストール不要。PC の Chrome か Edge で開いて、クリックで始まる。

## ダウンロード

[**最新版のダウンロード（GitHub Releases）**](https://github.com/HarryNox/buppa-fes/releases/latest)

| 環境 | ファイル | 起動 |
|---|---|---|
| Windows 10 / 11（64 ビット） | `buppa-fes-<バージョン>-windows.zip` | 展開して `BuppaFes.exe` |
| macOS 12 以降（Apple シリコン・Intel） | `buppa-fes-<バージョン>-mac.zip` | 展開して `BuppaFes.app`（初回は下の「注意」を参照） |

## スクリーンショット

| | |
|---|---|
| ![群れに囲まれる](docs/screenshots/m3_webgl_play.png) | ![山車ロボのボス](docs/screenshots/m3_boss_bomb_hit.png) |

![リザルト](docs/screenshots/m3_aspect_16x9_result.png)

## 操作と遊び方

| 操作 | キーボード＋マウス | ゲームパッド |
|---|---|---|
| 移動 | WASD | 左スティック |
| 視点 | マウス | 右スティック |
| 撃つ（押しっぱなし） | 左クリック | 右トリガー |
| 祭り爆弾（ゲージ満タン時） | 右クリック | 左トリガー |
| ジャンプ | Space | A |
| 一時停止メニュー（再開・やり直し・設定・タイトルへ） | Esc / P | Start |
| ゲーム終了（タイトルで。ダウンロード版のみ） | Esc | B |

- タイトルでクリック（または A）するとすぐ始まる。初回だけ画面の左に操作の説明が数秒出る（プレイは止まらない）。
- 体力が 0 になったらリザルト。クリックで即リトライ、Esc（または B）でタイトルへ。
- やめるとき：プレイ中に Esc（Start）で一時停止 →「タイトルへ」→ タイトルで Esc（B）か右下の「ゲーム終了」→「終了する」。ブラウザ版に終了ボタンはない（タブを閉じる）。
- 設定（タイトルで Tab／Y、ブラウザ版は Esc でも。または一時停止メニューから）：マウス・パッド感度、上下反転、全体・BGM・効果音の音量、画質（低・中・高）、画面の揺れ、FPS 表示。この PC／ブラウザに保存される。
- 敵に体当たりされると体力が減る。倒すと少し回復する。
- 倒すほどコンボと祭りゲージが伸びる。コンボ 50 でフィーバー（連射アップ・画面が金色・BGM がテンポアップ）、ゲージ満タンで祭り爆弾が撃てて画面中の敵を一掃。詳しくは [docs/festival.md](docs/festival.md)。
- スコアは撃破 × コンボ倍率（フィーバー中は 2 倍）。ハイスコアはこの PC／ブラウザに保存される。
- F3（または設定の「FPS 表示」）で FPS と敵の数を表示。

## 動作環境

- **ブラウザ版**：WebGL 2 が使える PC のブラウザ。Chrome・Edge を推奨（Safari・Firefox は動作未確認）。スマートフォン・タブレットには対応していない（マウスとキーボード、またはゲームパッドで遊ぶ）。
- **Windows 版**：Windows 10 / 11（64 ビット）、DirectX 11 以上に対応した GPU。
- **macOS 版**：macOS 12 以降。Apple シリコンと Intel の両方で動くユニバーサル版。
- 画質（低・中・高）は設定で変えられる。重いと感じたら「低」に。高解像度の画面では最初から「中」になる。

## 注意

- **macOS で「開発元を検証できません」と出て開けない**：このアプリは Apple の公証を受けていない。一度ダブルクリックして警告を「完了」で閉じたあと、**システム設定 ＞ プライバシーとセキュリティ** の下のほうにある「このまま開く」を押す（macOS 14 以前は、アプリを Control＋クリック ＞「開く」）。2 回目からはふつうに開く。
- **Windows で「PC が保護されました」と出る**：署名のないアプリのため。「詳細情報」＞「実行」で起動する。zip は「すべて展開」してから、フォルダごと使う。
- **ブラウザ版**
  - 読み込みは初回 約 27 MB（2 回目からはキャッシュで速い）。
  - 音がクリックまで止められるブラウザでは、読み込み後に「クリックして入場」を 1 回挟む。
  - クリックでマウスが固定される。Esc でマウスが離れ、一時停止メニューが開く。全画面ボタンは右上（プレイ中は隠れる）。
  - ハイスコアと設定はブラウザに保存される（サイトのデータを消すと消える）。

## クレジット

企画・プログラム・3D モデル・テクスチャ・効果音・BGM は全てこのプロジェクトで自作（多くはスクリプトから生成）。
外から借りているのはフォント 2 書体だけ：[M PLUS Rounded 1c](https://fonts.google.com/specimen/M+PLUS+Rounded+1c)（The Rounded M+ Project Authors）と [Dela Gothic One](https://fonts.google.com/specimen/Dela+Gothic+One)（The Dela Gothic One Project Authors）、どちらも SIL Open Font License 1.1。
Unity 6 で制作。素材ごとの一覧は [docs/CREDITS.md](docs/CREDITS.md)。

## ライセンス

- プログラム：[MIT License](LICENSE)
- 絵・3D モデル・音・文書：[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/deed.ja)（範囲とクレジットの書き方は [LICENSE-ASSETS.md](LICENSE-ASSETS.md)）
- フォント：SIL Open Font License 1.1（[M PLUS Rounded 1c](Assets/_Project/Fonts/OFL-MPLUSRounded1c.txt)・[Dela Gothic One](Assets/_Project/Fonts/OFL-DelaGothicOne.txt)）
- Unity エンジンとパッケージは Unity の規約に従う

---

## 開発者向け

- Unity **6000.5.6f1**（URP / Input System）。対応：WebGL（ブラウザ）、macOS、Windows
- clone の前に `git lfs install`（音・画像・モデル・フォントは Git LFS）

```sh
git clone https://github.com/HarryNox/buppa-fes.git
```

Unity Hub から開き、`Assets/_Project/Scenes/Game.unity` を Play。
シーンと一部のアートはコードから生成している（メニュー **BuppaFes > Rebuild Game Scene**）。

- [開発規約](docs/DEVELOPMENT.md)：フォルダ構成、設計の決まりごと、テストとビルドのコマンド、ブラウザ版の確かめ方
- [配布と公開](docs/RELEASE.md)：配布物を作るスクリプトと、GitHub Pages・Releases への出し方
- [性能の実測](docs/PERFORMANCE.md)：エディタ・ブラウザ・macOS 版の fps
- [ロードマップ](docs/ROADMAP.md)・[企画書](docs/企画書.pdf)・[祭りゲージとフィーバー](docs/festival.md)・[難度の調整](docs/balance.md)
