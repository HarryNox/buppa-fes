# ライセンスの範囲 / License scope

このリポジトリと配布物は、中身の種類ごとに 3 つのライセンスに分かれる。

| 中身 | ライセンス | 全文 |
|---|---|---|
| プログラム：C# スクリプト（`Assets/_Project/Scripts/`・`Tests/`）、シェーダー（`Assets/_Project/Shaders/`）、ツール（`Tools/`・`AudioSource/*.py`・`AudioSource/buppa_audio/`・`ArtSource/` の Python スクリプト）、ブラウザ版のページ（`Assets/WebGLTemplates/` の HTML・CSS・JavaScript） | MIT License | [LICENSE](LICENSE) |
| 素材：3D モデル（`.fbx`・`.blend`・`Assets/_Project/Meshes/`）、テクスチャと画像、効果音と BGM（`.wav`・`.ogg`）、マテリアル・シーン、スクリーンショットと文書（`docs/`、企画書を含む） | Creative Commons Attribution 4.0 International（CC BY 4.0） | <https://creativecommons.org/licenses/by/4.0/legalcode.ja> |
| フォント：`Assets/_Project/Fonts/*.ttf`、`Tools/Fonts/source/*.ttf`、`Assets/WebGLTemplates/BuppaFes/TemplateData/fonts/*.woff` | SIL Open Font License 1.1（第三者の書体） | `Assets/_Project/Fonts/OFL-*.txt` |

素材は全てこのプロジェクトで自作したもの（スクリプトでの生成を含む。一覧は [docs/CREDITS.md](docs/CREDITS.md)）。
素材を生成するスクリプトはプログラムなので MIT、そのスクリプトが出力した画像・モデル・音は素材なので CC BY 4.0 になる。
Unity エンジンとパッケージ（`Packages/` から入るもの、ビルドに含まれるエンジン本体）は Unity の規約に従い、上のどれにも含まれない。

## 素材に CC BY 4.0 を選んだ理由

- MIT はソフトウェア向けの条文で、絵や音に当てはめると「ソフトウェア」の範囲があいまいになる。素材には素材向けの定番である Creative Commons を使う。
- コードの MIT と同じく、改変・再配布・商用利用を自由に認め、求めるのはクレジットの表示だけにしたい。CC のうちこれに当たるのが CC BY。
- 非営利限定（NC）や改変禁止（ND）は、ファンアートや改造、動画での紹介のたびに確認が要るので付けない。クレジットも不要にする CC0 よりは、出どころが分かる CC BY を選んだ。

## クレジットの書き方（素材を使うとき）

> 「ぶっぱフェス (BUPPA FES)」の素材 by HarryNox, CC BY 4.0, https://github.com/HarryNox/buppa-fes

変更を加えた場合はその旨も書く（CC BY 4.0 の条件）。

---

**English summary.** Source code is MIT ([LICENSE](LICENSE)). All art, 3D models, audio, scenes,
screenshots and documents were made for this project and are licensed under
[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) — credit: "BUPPA FES assets by HarryNox, CC BY 4.0,
https://github.com/HarryNox/buppa-fes". The bundled fonts (M PLUS Rounded 1c, Dela Gothic One) are third-party
fonts under the SIL Open Font License 1.1. The Unity engine and packages are under Unity's own terms.
