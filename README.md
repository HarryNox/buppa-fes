# ぶっぱフェス (BUPPA FES)

**「考えるな、撃て。」** 押しっぱなしで撃つだけで、画面が敵と爆発と紙吹雪で埋まる 1 人用 FPS。

夜祭りの円形広場に、ロボットの群れが四方から押し寄せてくる。弾は無限、リロードなし、弱い自動照準つき。
立ち回りも戦略もいらない。敵が多い方を向いて、撃ちまくるだけ。

![連射中](docs/screenshots/m0_firing.png)

> 現在は **M0 手応え試作**（マシンガン＋ザコ敵＋ウェーブ）。今後の予定は [docs/ROADMAP.md](docs/ROADMAP.md)。

## 遊び方

| 操作 | キーボード＋マウス | ゲームパッド |
|---|---|---|
| 移動 | WASD | 左スティック |
| 視点 | マウス | 右スティック |
| 撃つ（押しっぱなし） | 左クリック | 右トリガー |
| ジャンプ | Space | A |
| ポーズ | Esc / P | Start |

- クリック（または A）で開始。体力が 0 になったらクリックで即リトライ。
- 敵に体当たりされると体力が減る。倒すと少し回復する。
- F3 で FPS と敵の数を表示。

## 開発

- Unity **6000.5.6f1**（URP / Input System）
- 対応：WebGL（ブラウザ）、macOS、Windows
- clone の前に `git lfs install`（音・画像は Git LFS）

```sh
git clone https://github.com/HarryNox/buppa-fes.git
```

Unity Hub から開き、`Assets/_Project/Scenes/Game.unity` を Play。
シーンと仮アートはコードから生成している（メニュー **BuppaFes > Rebuild Game Scene**）。

フォルダ構成、設計の決まりごと、テストとビルドのコマンドは [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) を参照。

### 性能

2026-12-15 実測。Apple M4 / 16 GB、Unity 6000.5.6f1 のエディタ（バッチモード）で Play、1600×900 描画、連射しながら測った。

| 状況 | 敵の数 | CPU フレーム時間 | GPU フレーム時間 | fps |
|---|---|---|---|---|
| 連射・撃破・爆発が続く（8 回サンプル） | 136〜168 | 4.2〜10.1 ms（中央値 約 6.8 ms） | 1.9〜6.0 ms | 113〜248（最悪でも 60 の倍近い） |
| 敵 150 体が正面に並ぶ（静止に近い） | 150 | 7.6 ms | — | 138 |

160 体時の描画: SetPass 41・バッチ 12・三角形 約 14 万。
計測は `diagnostics get_performance` と HUD の F3 表示。エディタ計測なので、ビルド版はこれより軽い見込み（ビルド版・WebGL は未計測）。

![敵 150 体](docs/screenshots/m0_horde_150.png)

## ドキュメント

- [企画書](docs/企画書.pdf)
- [ロードマップ（M0〜M3 と完成条件）](docs/ROADMAP.md)
- [開発規約](docs/DEVELOPMENT.md)
- [素材ライセンス](docs/CREDITS.md)

## ライセンス

コードと自作素材の扱いは未定（公開リポジトリだが、ライセンスを付けるまでは著作権者に帰属）。
使っている素材は全て自作で、詳細は [CREDITS.md](docs/CREDITS.md)。
