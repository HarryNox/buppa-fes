# 音素材一覧（本番用）

置き場所：`Assets/_Project/Audio/Library/`（ゲームの仮音 `Assets/_Project/Audio/` 直下とは別）。
再生成：`python3 AudioSource/build.py`（検証と本文書の更新は `python3 AudioSource/verify.py`）。

## 命名規則

- BGM：`bgm_<場面>.ogg`（ステレオ、Vorbis q8、ファイル全体がループ）
- 効果音：`sfx_<分類>_<名前>_<2 桁の番号>.wav`（44.1 kHz / 16 bit / モノラル）。番号はバリエーション。1 種しか無いものも `_01` を付ける。ループ素材は名前に `_loop` を含む。
- 分類：`weapon` 武器 / `shell` 薬莢 / `hit` ヒット / `explosion` 爆発 / `debris` 破片 / `combo` `jingle` `gauge` `bomb` `fever` 祭り演出 / `player` プレイヤー / `ui` UI / `event` 進行

## BGM（5 曲）

| ファイル | 用途 | テンポ | 小節 | 長さ | ループ |
|---|---|---|---|---|---|
| `bgm_title.ogg` | タイトル画面 | 120 BPM | 16 | 32.00 秒 | 全体（0〜1411200 サンプル） |
| `bgm_battle_normal.ogg` | 通常戦闘 | 150 BPM | 40 | 64.00 秒 | 全体（0〜2822400 サンプル） |
| `bgm_battle_fever.ogg` | フィーバー中（通常戦闘と同じ曲・同じ調・同じ 40 小節） | 168 BPM | 40 | 57.14 秒 | 全体（0〜2520000 サンプル） |
| `bgm_boss.ogg` | ボス戦 | 140 BPM | 32 | 54.86 秒 | 全体（0〜2419200 サンプル） |
| `bgm_result.ogg` | リザルト画面 | 100 BPM | 16 | 38.40 秒 | 全体（0〜1693440 サンプル） |

## 効果音（79 ファイル）

| ファイル | 分類 | 用途 | 長さ | ループ |
|---|---|---|---|---|
| `sfx_weapon_mg_01.wav` | 発射 | マシンガンの発射（5 種。連射時は毎回ランダムに選び、同じ番号を続けない） | 0.15 秒 | — |
| `sfx_weapon_mg_02.wav` | 発射 | マシンガンの発射（5 種。連射時は毎回ランダムに選び、同じ番号を続けない） | 0.15 秒 | — |
| `sfx_weapon_mg_03.wav` | 発射 | マシンガンの発射（5 種。連射時は毎回ランダムに選び、同じ番号を続けない） | 0.16 秒 | — |
| `sfx_weapon_mg_04.wav` | 発射 | マシンガンの発射（5 種。連射時は毎回ランダムに選び、同じ番号を続けない） | 0.15 秒 | — |
| `sfx_weapon_mg_05.wav` | 発射 | マシンガンの発射（5 種。連射時は毎回ランダムに選び、同じ番号を続けない） | 0.15 秒 | — |
| `sfx_weapon_shotgun_01.wav` | 発射 | ショットガンの発射 | 0.70 秒 | — |
| `sfx_weapon_shotgun_02.wav` | 発射 | ショットガンの発射 | 0.67 秒 | — |
| `sfx_weapon_shotgun_03.wav` | 発射 | ショットガンの発射 | 0.70 秒 | — |
| `sfx_weapon_shotgun_pump_01.wav` | 操作音 | ショットガンのポンプ（発射の後に任意で） | 0.29 秒 | — |
| `sfx_weapon_rocket_01.wav` | 発射 | ロケットランチャーの発射（着弾は sfx_explosion_large / medium） | 1.39 秒 | — |
| `sfx_weapon_rocket_02.wav` | 発射 | ロケットランチャーの発射（着弾は sfx_explosion_large / medium） | 1.40 秒 | — |
| `sfx_weapon_laser_01.wav` | 発射 | レーザーの発射（単発） | 0.43 秒 | — |
| `sfx_weapon_laser_02.wav` | 発射 | レーザーの発射（単発） | 0.40 秒 | — |
| `sfx_weapon_laser_03.wav` | 発射 | レーザーの発射（単発） | 0.43 秒 | — |
| `sfx_weapon_laser_beam_loop_01.wav` | 発射 | レーザー照射中のループ（押しっぱなしの間ループ再生） | 2.00 秒 | ループ |
| `sfx_weapon_hanabi_01.wav` | 発射 | 花火砲の発射（筒の音＋打ち上げの笛） | 0.92 秒 | — |
| `sfx_weapon_hanabi_02.wav` | 発射 | 花火砲の発射（筒の音＋打ち上げの笛） | 0.92 秒 | — |
| `sfx_weapon_hanabi_burst_01.wav` | 爆発 | 花火砲の着弾・炸裂（パーン＋パチパチ） | 2.17 秒 | — |
| `sfx_weapon_hanabi_burst_02.wav` | 爆発 | 花火砲の着弾・炸裂（パーン＋パチパチ） | 1.99 秒 | — |
| `sfx_weapon_hanabi_burst_03.wav` | 爆発 | 花火砲の着弾・炸裂（パーン＋パチパチ） | 2.02 秒 | — |
| `sfx_shell_01.wav` | 薬莢 | 薬莢の落下（石畳で跳ねる） | 0.26 秒 | — |
| `sfx_shell_02.wav` | 薬莢 | 薬莢の落下（石畳で跳ねる） | 0.24 秒 | — |
| `sfx_shell_03.wav` | 薬莢 | 薬莢の落下（石畳で跳ねる） | 0.29 秒 | — |
| `sfx_shell_04.wav` | 薬莢 | 薬莢の落下（石畳で跳ねる） | 0.26 秒 | — |
| `sfx_hit_01.wav` | ヒット | ヒット音（ザコ・ダッシュ） | 0.14 秒 | — |
| `sfx_hit_02.wav` | ヒット | ヒット音（ザコ・ダッシュ） | 0.14 秒 | — |
| `sfx_hit_03.wav` | ヒット | ヒット音（ザコ・ダッシュ） | 0.14 秒 | — |
| `sfx_hit_04.wav` | ヒット | ヒット音（ザコ・ダッシュ） | 0.14 秒 | — |
| `sfx_hit_heavy_01.wav` | ヒット | ヒット音（デカブツ・ボス用の重い金属音） | 0.26 秒 | — |
| `sfx_hit_heavy_02.wav` | ヒット | ヒット音（デカブツ・ボス用の重い金属音） | 0.26 秒 | — |
| `sfx_explosion_small_01.wav` | 爆発 | ロボ撃破の爆発・小（ザコ） | 0.83 秒 | — |
| `sfx_explosion_small_02.wav` | 爆発 | ロボ撃破の爆発・小（ザコ） | 0.78 秒 | — |
| `sfx_explosion_small_03.wav` | 爆発 | ロボ撃破の爆発・小（ザコ） | 0.85 秒 | — |
| `sfx_explosion_medium_01.wav` | 爆発 | ロボ撃破の爆発・中（ダッシュ・ロケット着弾） | 1.45 秒 | — |
| `sfx_explosion_medium_02.wav` | 爆発 | ロボ撃破の爆発・中（ダッシュ・ロケット着弾） | 1.41 秒 | — |
| `sfx_explosion_large_01.wav` | 爆発 | ロボ撃破の爆発・大（デカブツ・ボス） | 2.17 秒 | — |
| `sfx_explosion_large_02.wav` | 爆発 | ロボ撃破の爆発・大（デカブツ・ボス） | 2.20 秒 | — |
| `sfx_debris_01.wav` | 破片 | 破片の散らばり（爆発の直後に重ねる） | 0.50 秒 | — |
| `sfx_debris_02.wav` | 破片 | 破片の散らばり（爆発の直後に重ねる） | 1.00 秒 | — |
| `sfx_debris_03.wav` | 破片 | 破片の散らばり（爆発の直後に重ねる） | 0.78 秒 | — |
| `sfx_combo_step_01.wav` | 祭り演出 | コンボの段階音（01→08 で上がっていく。8 段目以降は 08 を繰り返す） | 0.55 秒 | — |
| `sfx_combo_step_02.wav` | 祭り演出 | コンボの段階音（01→08 で上がっていく。8 段目以降は 08 を繰り返す） | 0.55 秒 | — |
| `sfx_combo_step_03.wav` | 祭り演出 | コンボの段階音（01→08 で上がっていく。8 段目以降は 08 を繰り返す） | 0.55 秒 | — |
| `sfx_combo_step_04.wav` | 祭り演出 | コンボの段階音（01→08 で上がっていく。8 段目以降は 08 を繰り返す） | 0.55 秒 | — |
| `sfx_combo_step_05.wav` | 祭り演出 | コンボの段階音（01→08 で上がっていく。8 段目以降は 08 を繰り返す） | 0.55 秒 | — |
| `sfx_combo_step_06.wav` | 祭り演出 | コンボの段階音（01→08 で上がっていく。8 段目以降は 08 を繰り返す） | 0.55 秒 | — |
| `sfx_combo_step_07.wav` | 祭り演出 | コンボの段階音（01→08 で上がっていく。8 段目以降は 08 を繰り返す） | 0.52 秒 | — |
| `sfx_combo_step_08.wav` | 祭り演出 | コンボの段階音（01→08 で上がっていく。8 段目以降は 08 を繰り返す） | 0.52 秒 | — |
| `sfx_jingle_kill_01.wav` | 祭り演出 | 節目のジングル・小（例：10 KILL!） | 1.14 秒 | — |
| `sfx_jingle_kill_02.wav` | 祭り演出 | 節目のジングル・中（例：50 KILL!） | 1.62 秒 | — |
| `sfx_jingle_kill_03.wav` | 祭り演出 | 節目のジングル・大（例：100 KILL!） | 2.33 秒 | — |
| `sfx_gauge_full_01.wav` | 祭り演出 | 祭りゲージ満タン | 1.43 秒 | — |
| `sfx_bomb_matsuri_01.wav` | 爆発 | 祭り爆弾（打ち上げ→大爆発を 1 本にしたもの。炸裂は 1.35 秒） | 5.26 秒 | — |
| `sfx_bomb_launch_01.wav` | 祭り演出 | 祭り爆弾の打ち上げだけ（演出と合わせたい場合に分割版を使う） | 1.45 秒 | — |
| `sfx_bomb_burst_01.wav` | 爆発 | 祭り爆弾の炸裂だけ | 3.91 秒 | — |
| `sfx_fever_start_01.wav` | 祭り演出 | フィーバー突入 | 2.29 秒 | — |
| `sfx_weapon_pickup_01.wav` | プレイヤー | 武器箱を拾う | 0.68 秒 | — |
| `sfx_weapon_expire_01.wav` | プレイヤー | 武器の時間切れ（マシンガンに戻る） | 0.84 秒 | — |
| `sfx_weapon_expire_warn_01.wav` | プレイヤー | 武器の時間切れ間近（残り数秒で繰り返し鳴らす） | 0.18 秒 | — |
| `sfx_player_hurt_01.wav` | プレイヤー | 被弾（3 種） | 0.30 秒 | — |
| `sfx_player_hurt_02.wav` | プレイヤー | 被弾（3 種） | 0.30 秒 | — |
| `sfx_player_hurt_03.wav` | プレイヤー | 被弾（3 種） | 0.30 秒 | — |
| `sfx_player_lowhealth_loop_01.wav` | プレイヤー | 体力の低下警告（心音、1.0 秒でループ） | 1.00 秒 | ループ |
| `sfx_player_jump_01.wav` | プレイヤー | ジャンプ | 0.32 秒 | — |
| `sfx_player_land_01.wav` | プレイヤー | 着地 | 0.19 秒 | — |
| `sfx_player_land_02.wav` | プレイヤー | 着地 | 0.19 秒 | — |
| `sfx_player_footstep_01.wav` | プレイヤー | 足音（6 種、砂利） | 0.08 秒 | — |
| `sfx_player_footstep_02.wav` | プレイヤー | 足音（6 種、砂利） | 0.08 秒 | — |
| `sfx_player_footstep_03.wav` | プレイヤー | 足音（6 種、砂利） | 0.08 秒 | — |
| `sfx_player_footstep_04.wav` | プレイヤー | 足音（6 種、砂利） | 0.08 秒 | — |
| `sfx_player_footstep_05.wav` | プレイヤー | 足音（6 種、砂利） | 0.08 秒 | — |
| `sfx_player_footstep_06.wav` | プレイヤー | 足音（6 種、砂利） | 0.08 秒 | — |
| `sfx_ui_cursor_01.wav` | UI | UI カーソル移動 | 0.08 秒 | — |
| `sfx_ui_select_01.wav` | UI | UI 決定 | 0.49 秒 | — |
| `sfx_ui_back_01.wav` | UI | UI 戻る | 0.30 秒 | — |
| `sfx_event_wave_start_01.wav` | 進行 | ウェーブ開始 | 2.18 秒 | — |
| `sfx_event_boss_appear_01.wav` | 進行 | ボス登場 | 4.19 秒 | — |
| `sfx_event_gameover_01.wav` | 進行 | ゲームオーバー | 3.91 秒 | — |
| `sfx_event_highscore_01.wav` | 進行 | ハイスコア更新 | 2.99 秒 | — |

## 依頼項目との対応

| 依頼項目 | ファイル |
|---|---|
| BGM タイトル | `bgm_title.ogg` |
| BGM 通常戦闘 | `bgm_battle_normal.ogg` |
| BGM フィーバー | `bgm_battle_fever.ogg` |
| BGM ボス戦 | `bgm_boss.ogg` |
| BGM リザルト | `bgm_result.ogg` |
| マシンガン（3 種以上） | `sfx_weapon_mg_01〜05` |
| ショットガン | `sfx_weapon_shotgun_01〜03（＋pump_01）` |
| ロケット | `sfx_weapon_rocket_01〜02` |
| レーザー | `sfx_weapon_laser_01〜03（＋beam_loop_01）` |
| 花火砲 | `sfx_weapon_hanabi_01〜02（＋hanabi_burst_01〜03）` |
| 薬莢の落下 | `sfx_shell_01〜04` |
| 着弾・ヒット音（複数） | `sfx_hit_01〜04、sfx_hit_heavy_01〜02` |
| ロボ撃破の爆発（小・中・大） | `sfx_explosion_small_01〜03 / medium_01〜02 / large_01〜02` |
| 破片の散らばり | `sfx_debris_01〜03` |
| コンボの段階音 | `sfx_combo_step_01〜08` |
| 節目のジングル | `sfx_jingle_kill_01〜03` |
| 祭りゲージ満タン | `sfx_gauge_full_01` |
| 祭り爆弾 | `sfx_bomb_matsuri_01（分割版 sfx_bomb_launch_01 / sfx_bomb_burst_01）` |
| フィーバー突入 | `sfx_fever_start_01` |
| 武器を拾う | `sfx_weapon_pickup_01` |
| 武器の時間切れ | `sfx_weapon_expire_01（予告 sfx_weapon_expire_warn_01）` |
| 被弾 | `sfx_player_hurt_01〜03` |
| 体力の低下警告 | `sfx_player_lowhealth_loop_01` |
| ジャンプ・着地 | `sfx_player_jump_01 / sfx_player_land_01〜02` |
| 足音 | `sfx_player_footstep_01〜06` |
| UI 決定・カーソル移動 | `sfx_ui_select_01 / sfx_ui_cursor_01（＋ui_back_01）` |
| ウェーブ開始 | `sfx_event_wave_start_01` |
| ボス登場 | `sfx_event_boss_appear_01` |
| ゲームオーバー | `sfx_event_gameover_01` |
| ハイスコア更新 | `sfx_event_highscore_01` |

## 統合時の目安

- 効果音は種類ごとの相対音量を揃えて納品しているので、AudioSource の volume は基本 1.0 のまま、全体はミキサーのグループ（BGM / SFX / UI）で調整する。
- マシンガンは 01〜05 から毎回ランダムに選び（直前と同じ番号を避ける）、pitch を ±3% 程度揺らすとさらに自然。
- 爆発は `sfx_explosion_*` と `sfx_debris_*` を同時に鳴らすと破片が飛び散る感じが出る。
- BGM の切り替え（通常戦闘⇔フィーバー）は `docs/audio-loops.md` の「切り替え」を参照。
