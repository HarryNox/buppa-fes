# 配布と公開

ブラウザ版は GitHub Pages（<https://harrynox.github.io/buppa-fes/>）、ダウンロード版は GitHub Releases に置く。
作るのも出すのも `Tools/Release/` のスクリプト 2 本で、手作業はない。

## 1. ビルドとパッケージ：`build_release.py`

```sh
tako queue python3 Tools/Release/build_release.py
```

- `BuildScript` の WebGL・macOS・Windows を順に、バッチモードの Unity で 1 本ずつビルドする（ログは `Logs/release-*.log`）。前のビルドは先に消すので、古いファイルは混ざらない。
- このプロジェクトを開いている Unity が他にあると失敗する（同じプロジェクトは 1 つの Unity でしか開けない）。閉じてから回す。
- バージョンは PlayerSettings の Version（`bundleVersion`）。`--version 1.0.1` で上書きできる。
- `--skip-build` で、`Builds/` にあるビルドを包み直すだけにできる。

出力は `Builds/Release/<バージョン>/`（リポジトリには入らない）:

| ファイル | 中身 |
|---|---|
| `buppa-fes-<v>-mac.zip` | `buppa-fes-<v>-mac/` に `BuppaFes.app`（Apple シリコン・Intel 両対応、アドホック署名）、`README.txt`、`LICENSE.txt`、`LICENSE-ASSETS.md`、`CREDITS.md`、`Licenses/`（フォントの OFL）。`ditto` で固めるので、アプリの署名と実行権限が崩れない |
| `buppa-fes-<v>-windows.zip` | `buppa-fes-<v>-windows/` に `BuppaFes.exe`・`BuppaFes_Data/`・`UnityPlayer.dll` ほかと同じ文書（README は CRLF・BOM 付き） |
| `buppa-fes-<v>-webgl.zip` | ブラウザ版一式（`index.html` が zip の直下。itch.io などに置く用） |
| `pages/` | GitHub Pages に出すサイト（ブラウザ版一式＋`.nojekyll`＋LFS を切る `.gitattributes`） |
| `SHA256SUMS.txt`、`release-notes.md` | リリースに添えるハッシュと本文 |

Burst のデバッグ情報（`*_BurstDebugInformation_DoNotShip`）はどれにも入らない。zip の中の README の元は `Tools/Release/dist-readme*.txt`、リリースの本文の元は `Tools/Release/release-notes.md`。

## 2. GitHub Pages：`publish.py pages`

```sh
python3 Tools/Release/publish.py pages           # 下見（commit を作って中身を確かめるだけ）
python3 Tools/Release/publish.py pages --push    # 公開
```

**方式：`gh-pages` ブランチに WebGL の出力だけを置く。** `--push` は `pages/` を親のない 1 コミットにして `origin/gh-pages` を置き換え（force push）、Pages が切れていれば `gh-pages` の `/` から配信する設定で有効にする。

`main` の `docs/` から配信する方式にしなかった理由:

- **LFS**：`main` の `.gitattributes` は `*.png`・`*.woff` などを Git LFS に送る。GitHub Pages は LFS のファイルを配信しない（ポインタの文字列が届く）ので、`docs/` に置くとブラウザ版のアイコンやフォントが壊れる。例外の設定を足すより、LFS と無縁のブランチに分けるほうが確実。`pages/.gitattributes`（`* -text -filter -diff -merge`）でそのツリーの LFS と改行変換を切り、下見の段階で全ファイルがバイト単位で一致すること（LFS のポインタになっていないこと）を確かめる。
- **容量**：ブラウザ版は 1 回 約 27 MB（ほぼ圧縮済みのバイナリで、差分が効かない）。`main` に入れると、更新のたびに clone が重くなる。`gh-pages` は毎回 1 コミットで置き換えるので、古いビルドは参照されなくなり、リポジトリの容量は増え続けない。
- **履歴**：`main` の履歴がビルドの更新で埋まらない。GitHub Actions も要らない。

Pages は `Content-Encoding` を付けられないが、ビルドは gzip＋Decompression Fallback なので、読み込み側が自分で展開して起動する（`Tools/WebGL/serve.py` を `--gzip` なしで動かすと同じ条件で確かめられる）。

### 公開前の確認（Pages と同じ条件）

```sh
mkdir -p /tmp/site && ln -sfn "$PWD/Builds/Release/<v>/pages" /tmp/site/buppa-fes
python3 Tools/WebGL/serve.py --dir /tmp/site       # gzip ヘッダーなし
open http://127.0.0.1:8000/buppa-fes/               # Pages と同じくサブパスで開く
```

## 3. GitHub Releases：`publish.py github`

```sh
python3 Tools/Release/publish.py github          # 下見（作られるリリースとファイルを表示）
python3 Tools/Release/publish.py github --push   # リリース v<v> を作り、zip 3 つと SHA256SUMS.txt を添付
```

今いるコミット（HEAD）にタグ `v<v>` を作る。HEAD が `origin/main` に入っていないとき、同じタグのリリースがもうあるときは止まる。`gh` にリポジトリへ push できるアカウントでログインしておく。

## 公開の順番

1. `main` を最新にし、テストが全部 green であることを確かめる
2. `tako queue python3 Tools/Release/build_release.py`
3. 出来たものを起動して確かめる（macOS の zip を展開して起動、ブラウザ版を上の手順で）
   - 画面がロック中・ウィンドウにフォーカスがないときは OS のキーがアプリに届かない。`-qa-keys` で入力をプレイヤーの中に入れて撮る（書式は `Diagnostics/QaKeys.cs`）。例：`BuppaFes.app/Contents/MacOS/BuppaFes -qa-keys "wait 6; key Enter; wait 3; key Escape; shot /tmp/pause.png"`
4. `python3 Tools/Release/publish.py pages --push`
5. `python3 Tools/Release/publish.py github --push`
6. <https://harrynox.github.io/buppa-fes/> と <https://github.com/HarryNox/buppa-fes/releases/latest> を開いて確かめる

## 署名について

macOS 版はアドホック署名のみ（Apple Developer ID での署名と公証はしていない）、Windows 版も署名なし。
そのため初回起動で macOS は Gatekeeper、Windows は SmartScreen の警告が出る。開き方は README と zip の中の `README.txt` に書いてある。

## リハーサルの記録（2026-12-16、main 0cd10a4 ＋この仕組み、バージョン 0.1.0）

`build_release.py` を最初から最後まで回した（WebGL 114 秒・macOS 36 秒・Windows 451 秒）。どのビルドもエラー 0（Windows の警告 42 はエンジンのレイトレーシング用シェーダーなどで、Mac から Windows 向けに作るときに出るもの）。

| 出力 | 大きさ |
|---|---|
| `buppa-fes-0.1.0-mac.zip` | 56.1 MB |
| `buppa-fes-0.1.0-windows.zip` | 47.7 MB（187 ファイル） |
| `buppa-fes-0.1.0-webgl.zip` | 26.4 MB |
| `pages/` | 26.9 MB（16 ファイル。`publish.py pages` の下見で LFS のポインタなしを確認） |

- macOS：zip を展開した `BuppaFes.app` は署名の検査（`codesign --verify --deep --strict`）を通り、ユニバーサル（x86_64・arm64）。`open -g` で起動してエラーなし、`-bench` で敵 150 体を出した画面 ↓
- Windows：起動はできないので中身を確認。フォルダ 1 つの下に `BuppaFes.exe`（PE32+ x86-64）・`BuppaFes_Data/`・`UnityPlayer.dll`・`D3D12/`・`MonoBleedingEdge/` と文書がそろい、Burst のデバッグ情報は入っていない。
- ブラウザ：`pages/` を `/buppa-fes/` のサブパスに置き、`serve.py`（gzip ヘッダーなし）からヘッドレス Chrome で開いた。`.unityweb` は `Content-Encoding` なしで届き、音の入場ゲート → タイトル → プレイ（敵 150 体を維持、連射で 137 体撃破、60fps）まで進み、エラー表示は出なかった。

![ブラウザ版（Pages と同じ条件）](screenshots/m3_release_pages_play.png)

![macOS 版（zip から展開した .app）](screenshots/m3_release_macos_app.png)
