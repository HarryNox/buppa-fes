# AudioSource — ぶっぱフェスの音の元データ

BGM と効果音はすべて、このフォルダのスクリプトから合成して作る（録音・外部素材なし）。
乱数は固定 seed なので、何度生成しても同じ音になる。

## 生成と検証

```sh
python3 AudioSource/build.py        # 効果音と BGM を Assets/_Project/Audio/Library/ へ書き出す
python3 AudioSource/build.py sfx    # 効果音だけ（数十秒）
python3 AudioSource/build.py bgm    # BGM だけ（数分・メモリ 2 GB 程度。重いので tako queue 経由を推奨）
python3 AudioSource/verify.py       # 計測・画像（docs/audio-check/）・文書（docs/audio-*.md）を更新。基準外なら終了コード 1
```

必要なもの：Python 3.10 以上、numpy、scipy、matplotlib（verify のみ）、ffmpeg（libvorbis 付き。場所は環境変数 `FFMPEG` で変更可）。

## 構成

| ファイル | 中身 |
|---|---|
| `buppa_audio/dsp.py` | 発振器（polyBLEP）・フィルタ・撥弦の物理モデル・残響・コンプ・リミッタ・BS.1770 のラウドネス |
| `buppa_audio/instruments.py` | 和太鼓・締太鼓・当たり鉦・篠笛・三味線・琴、歪みギター、EDM のドラムとシンセ |
| `buppa_audio/song.py` | ループ曲用のシーケンサとミキサ（継ぎ目が出ない「円環」処理） |
| `buppa_audio/music_battle.py` | 通常戦闘とフィーバー（同じ譜面、テンポと厚みだけ違う） |
| `buppa_audio/music_others.py` | ボス戦・タイトル・リザルト |
| `buppa_audio/sfx.py` | 効果音の定義と、種類ごとのラウドネス目標 |
| `build.py` | 生成・正規化・書き出し（wav 16 bit / ogg Vorbis q8） |
| `verify.py`, `docs_gen.py` | 計測と画像と文書 |
| `preview/` | マシンガンの連射試聴ファイル（ゲームには取り込まない） |
| `seam_ref/` | ogg 化する前の原音の継ぎ目付近（verify が符号化誤差を比べるのに使う。build が上書きする） |
| `manifest.json` | 生成結果の一覧（verify と文書の元データ。build が上書きする） |

## 音量の決め方

- BGM：統合ラウドネス -16 LUFS、真のピーク -1.2 dBTP 以下でマスタリング（ogg 化の誤差を見込む）。
- 効果音：最大モーメンタリ・ラウドネス（400 ms 窓）を種類ごとの目標に合わせ、真のピークは -1.55 dBTP で止める（ffmpeg の真のピーク計測との差を見込む）。
  目標は `sfx.py` の `registry()`。順位は 爆発（-9〜-13）> 発射（-13.5〜-18.5）> ヒット（-20〜-21）> UI（-22.5〜-26）。
