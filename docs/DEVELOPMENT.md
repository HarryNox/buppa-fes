# 開発規約

## 環境

- Unity **6000.5.6f1**（`/Applications/Unity/Hub/Editor/6000.5.6f1`）、URP 17.5、Input System 1.20、Test Framework 1.7
- 入力は Input System のみ（Active Input Handling = Input System Package）。旧 `UnityEngine.Input` は使わない
- 対応先：WebGL・macOS・Windows。どのコミットでも 3 つともビルドが通る状態を保つ
- 音・画像・モデル・フォントは Git LFS（`.gitattributes` 参照）。`git lfs install` を済ませてから clone する

## フォルダ構成

```
Assets/_Project/
  Scripts/Runtime/   BuppaFes.Runtime（ゲーム本体）
    Core/            Game（状態・撃破数・時間）、CursorLock
    Combat/          Health、AutoAim、Weapon と武器 5 種、WeaponArsenal、武器箱、ProjectileSystem、BlastSettings
    Enemies/         EnemySwarm（純 C# の群れシミュレーション・敵 4 種）、EnemySystem（描画・演出・範囲ダメージ API）、
                     EnemyRig / EnemyRenderer（関節アニメとインスタンシング描画）、DebrisSystem（破片）
    Player/          PlayerInputReader、FpsController、PlayerHealth
    Waves/           WaveDirector（純 C#・敵の構成と難度曲線）、WaveSpawner（出現・ボス降下）
    Festival/        FestivalMeter（純 C#：祭りゲージ・コンボ・フィーバー）、FestivalDirector、MatsuriBomb / BombStrike（祭り爆弾）、
                     FestivalHud、FestivalFx、FeverLook、FestivalAudio
    Scoring/         ScoreRules（純 C#）、HighScoreStore、ResultScreen
    Music/           MusicPlayer（BGM の切り替え・拍同期）、BeatSync（純 C#）
    Feedback/        FxSystem、SfxPlayer、CameraShake、HitStopTimer / HitStopController、WeaponFx / WeaponAudio
    UI/              Hud、WeaponHud
  Scripts/Editor/    BuppaFes.Editor（SceneBuilder、FestivalSceneBuilder、WeaponRigBuilder、EnemyAssets、AssetFactory、BuildScript）
  Tests/EditMode/    純ロジックのテスト
  Tests/PlayMode/    Game シーンを読み込む結合テスト
  Shaders/ Materials/ Meshes/ Textures/ Audio/ Settings/ Scenes/
Tools/Audio/         音量の計測（mix_check.py。--render でミックスを書き出して測る）
Tools/Fonts/         日本語フォントのサブセット作成（subset_fonts.py）
Tools/Icon/          アプリアイコンの作成（make_icon.py）
Tools/Release/       配布物のビルドと公開（build_release.py、publish.py）
Tools/WebGL/         ブラウザ版のローカル配信（serve.py）
docs/                企画書、ROADMAP、CREDITS、この規約、スクリーンショット
```

## 設計の決まりごと

- **ルールは純 C#、表示は MonoBehaviour。** 体力・自動照準・ウェーブ進行・群れの挙動・ヒットストップは Unity に依存しないクラスに置き、EditMode テストで固める。
- **プレイ中に Instantiate / Destroy しない。** 敵は固定数のプール、演出は共有パーティクルへの `Emit`、音は AudioSource プール。毎フレームのヒープ確保ゼロを保つ。
- **敵に Rigidbody / Collider を付けない。** 当たり判定は `EnemySwarm.Raycast`（球との交差）、押し合いは空間ハッシュ。敵 100 体以上・60fps の前提を崩さない。
- **シーンとアートはコードから生成する。** `BuppaFes > Rebuild Game Scene`（`SceneBuilder.Build`）が `Game.unity`・マテリアル・テクスチャ・メッシュを作り直す。シーンを手で直したら、同じ変更を `SceneBuilder` にも入れる（M2 で本番アートに置き換えるまで）。
- 新しい武器は `Weapon` を継承して `Fire()` を実装する。命中・撃破の演出は `EnemySystem.ApplyHit` が受け持つ。
- 素材を足したら `docs/CREDITS.md` に記録する。

## 検証のしかた

重いビルドやテストは `tako queue` 経由で走らせる。
ただし、このプロジェクトをバッチモードのエディタで開いたままにしているなら、新しい Unity を起動せずそのエディタで回す（同じプロジェクトは 1 つの Unity でしか開けず、メモリも増えない）:

```sh
export UNITY_PROJECT_PATH=$P
unity command test run --mode editor
unity command test run --mode playmode --async-tests true && unity command test status
unity command editor invoke_menu --path "BuppaFes/Build/macOS"   # WebGL も同様
```

`BuildScript` は `-executeMethod` で呼ばれたときだけエディタを終了する。

```sh
U=/Applications/Unity/Hub/Editor/6000.5.6f1/Unity.app/Contents/MacOS/Unity
P=$PWD

# シーン再生成
tako queue $U -batchmode -quit -projectPath $P -logFile Logs/scene.log -executeMethod BuppaFes.Editor.SceneBuilder.Build

# テスト（結果は Logs/*.xml）
tako queue $U -batchmode -projectPath $P -runTests -testPlatform EditMode -testResults Logs/editmode.xml -logFile Logs/editmode.log
tako queue $U -batchmode -projectPath $P -runTests -testPlatform PlayMode -testResults Logs/playmode.xml -logFile Logs/playmode.log

# ビルド（出力は Builds/、リポジトリには入れない）
tako queue $U -batchmode -quit -projectPath $P -logFile Logs/webgl.log -executeMethod BuppaFes.Editor.BuildScript.BuildWebGL
tako queue $U -batchmode -quit -projectPath $P -logFile Logs/mac.log -executeMethod BuppaFes.Editor.BuildScript.BuildMac
```

完了報告の前に必ず確認すること：

1. コンソールのコンパイルエラーと警告が 0
2. EditMode / PlayMode テストが全部 green
3. 実際に Play してゲーム画面を確認する（ビルドが通るだけでは遊べる証拠にならない）。スクリーンショットは `docs/screenshots/`
4. 性能に触れた変更では、敵 100 体以上の fps を実測する（ゲーム中に F3 で FPS 表示）
5. diff を読み直し、デバッグの残骸がないこと

## ブラウザ版（WebGL）を確かめる

- `BuildScript.BuildWebGL` は WebGL の設定をコードで固定する：ページは `Assets/WebGLTemplates/BuppaFes`（タイトル・読み込み画面・全画面ボタン・16:9 で余白なく収める配置）、gzip 圧縮＋Decompression Fallback（`Content-Encoding` を付けられない GitHub Pages でも起動する）、WebGL 2 のみ、品質レベルはデスクトップと同じ「PC」。
- 品質レベルを「Mobile」に戻さない。Mobile の URP 設定ではシェーダーのバリアントが変わり、WebGL では照明付きの描画が `GL_INVALID_OPERATION`（影用サンプラーに色テクスチャ）で拒否されて物が消える。
- `PC_RPAsset` の MSAA（と品質レベル PC の Anti Aliasing）は画質「中」と同じ 2x のままにする。4x で作られたパイプラインを実行中に 2x へ下げると、macOS のプレイヤーでは何も描かれず真っ黒になる（エラーも出ない。テスト `ThePipelineStartsAtTheMediumMsaa` が見張る）。
- ローカル配信：`python3 Tools/WebGL/serve.py`（GitHub Pages 相当）、`--gzip` で `Content-Encoding: gzip` 付き（itch.io など設定済みのホスト相当）。`http://127.0.0.1:8000/`。
- URL に `?fps` でブラウザ側のフレームレート表示、`?bench` で計測用の `WebBench`（`unityInstance.SendMessage("WebBench", "Horde", "150")` で敵 150 体を維持、`"Quality", "Low"` で画質切り替え。状態と fps をコンソールに出す）。どちらも付けなければ何も出ない。
- デスクトップのビルドは `-bench` で同じ計測ができる（自動で開始・敵を維持・`-bench-shot` で HUD 込みの画像を保存・`-bench-quit-after` で終了。画面がロック中でも撮れる）。
- ページは `alert()` を出さない。ポインターロックの拒否（Esc 直後の再クリックなど）は無視し、それ以外の実行時エラーは上部の小さな通知にする。音がクリックまで止められるブラウザでは「クリックして入場」を 1 回挟む。
- Esc でブラウザがマウスを放すと、`Cursor.lockState` は Locked のまま変わらない。`CursorLock` は WebGL ではページに実際の状態を問い合わせる（`CursorLock.jslib`）。

## Git

- `main` に直接コミットしてよい（段階ごとに区切ってコミット）
- `Library/`、`Logs/`、`Builds/`、`UserSettings/` はコミットしない
- コミットメッセージやドキュメントに生成ツールの名前・共著者表記を入れない

## バッチモードで入力を確かめる

バッチモードのエディタにはフォーカスされた Game ビューがないため、Input System は既定でキーボード・マウス入力を捨てる。
`unity command runtime simulate_key` の入力も届かない。確かめるときは Play 中に一時的に設定を変え、状態イベントを直接入れる:

```csharp
var st = InputSystem.settings;
st.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
st.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
var keyboard = InputSystem.AddDevice<Keyboard>();   // 終わったら InputSystem.RemoveDevice
InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
InputSystem.QueueStateEvent(InputSystem.AddDevice<Gamepad>(), new GamepadState { rightTrigger = 1f });
```

キーボードも `Keyboard.current` を使わず、設定を変えた後に足したものへ入れる。もとのキーボードは、フォーカスのないまま Play に入った時点で無効にされていて、設定を `IgnoreFocus` に変えても有効に戻らない（入れたイベントは捨てられる）。

マウス視点はカーソルがロックされているときだけ効く（ウィンドウのないバッチモードではロックできない）。
