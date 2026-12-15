# 音素材の計測結果

`python3 AudioSource/verify.py` が出力。計測は ffmpeg の `ebur128=peak=true+sample`。効果音は末尾に 0.5 秒の無音を足して測る（短い音でも 400 ms 窓のモーメンタリ値が出るように）。

判定：**すべて基準内**

## BGM（基準：統合ラウドネス -16 ± 0.5 LUFS、真のピーク ≤ -1.0 dBTP）

| ファイル | 統合 (LUFS) | LRA (LU) | 真のピーク (dBTP) | サンプルピーク (dBFS) | 判定 |
|---|---|---|---|---|---|
| `bgm_title.ogg` | -16.0 | 1.0 | -1.5 | -1.6 | OK |
| `bgm_battle_normal.ogg` | -16.0 | 2.8 | -1.7 | -1.8 | OK |
| `bgm_battle_fever.ogg` | -16.0 | 1.7 | -2.3 | -2.4 | OK |
| `bgm_boss.ogg` | -16.0 | 2.6 | -2.3 | -2.3 | OK |
| `bgm_result.ogg` | -16.0 | 0.9 | -1.3 | -1.3 | OK |

## 効果音（基準：サンプルピーク・真のピークとも ≤ -1.0 dBFS）

「最大 M」は最大モーメンタリ・ラウドネス（400 ms 窓）。種類ごとの相対バランスはこの値で揃えた。

| ファイル | 分類 | 長さ (秒) | 最大 M (LUFS) | 目標 | サンプルピーク | 真のピーク | 頭の無音 (ms) | 判定 |
|---|---|---|---|---|---|---|---|---|
| `sfx_weapon_mg_01.wav` | 発射 | 0.15 | -18.5 | -18.5 | -2.0 | -2.0 | 0.0 | OK |
| `sfx_weapon_mg_02.wav` | 発射 | 0.15 | -18.5 | -18.5 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_weapon_mg_03.wav` | 発射 | 0.16 | -18.5 | -18.5 | -1.7 | -1.7 | 0.0 | OK |
| `sfx_weapon_mg_04.wav` | 発射 | 0.15 | -18.5 | -18.5 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_weapon_mg_05.wav` | 発射 | 0.15 | -18.5 | -18.5 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_weapon_shotgun_01.wav` | 発射 | 0.70 | -14.3 | -14.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_weapon_shotgun_02.wav` | 発射 | 0.67 | -14.3 | -14.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_weapon_shotgun_03.wav` | 発射 | 0.70 | -14.1 | -14.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_weapon_shotgun_pump_01.wav` | 操作音 | 0.29 | -21.8 | -21.0 | -1.7 | -1.6 | 0.0 | OK |
| `sfx_weapon_rocket_01.wav` | 発射 | 1.39 | -13.5 | -13.5 | -2.1 | -2.1 | 0.0 | OK |
| `sfx_weapon_rocket_02.wav` | 発射 | 1.40 | -13.5 | -13.5 | -2.0 | -2.0 | 0.0 | OK |
| `sfx_weapon_laser_01.wav` | 発射 | 0.43 | -15.5 | -15.5 | -2.4 | -2.3 | 0.1 | OK |
| `sfx_weapon_laser_02.wav` | 発射 | 0.40 | -15.5 | -15.5 | -2.2 | -2.2 | 0.1 | OK |
| `sfx_weapon_laser_03.wav` | 発射 | 0.43 | -15.5 | -15.5 | -2.5 | -2.5 | 0.1 | OK |
| `sfx_weapon_laser_beam_loop_01.wav` | 発射 | 2.00 | -19.1 | -19.0 | -10.2 | -10.2 | 0.0 | OK |
| `sfx_weapon_hanabi_01.wav` | 発射 | 0.92 | -15.0 | -15.0 | -3.1 | -3.0 | 0.0 | OK |
| `sfx_weapon_hanabi_02.wav` | 発射 | 0.92 | -15.0 | -15.0 | -3.4 | -3.4 | 0.0 | OK |
| `sfx_weapon_hanabi_burst_01.wav` | 爆発 | 2.17 | -12.5 | -12.5 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_weapon_hanabi_burst_02.wav` | 爆発 | 1.99 | -12.5 | -12.5 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_weapon_hanabi_burst_03.wav` | 爆発 | 2.02 | -12.5 | -12.5 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_shell_01.wav` | 薬莢 | 0.26 | -28.0 | -28.0 | -6.1 | -5.0 | 0.0 | OK |
| `sfx_shell_02.wav` | 薬莢 | 0.24 | -28.0 | -28.0 | -7.4 | -7.3 | 0.0 | OK |
| `sfx_shell_03.wav` | 薬莢 | 0.29 | -28.0 | -28.0 | -6.8 | -6.8 | 0.0 | OK |
| `sfx_shell_04.wav` | 薬莢 | 0.26 | -28.0 | -28.0 | -6.0 | -5.5 | 0.0 | OK |
| `sfx_hit_01.wav` | ヒット | 0.14 | -21.0 | -21.0 | -2.1 | -2.1 | 0.0 | OK |
| `sfx_hit_02.wav` | ヒット | 0.14 | -21.0 | -21.0 | -1.7 | -1.6 | 0.0 | OK |
| `sfx_hit_03.wav` | ヒット | 0.14 | -21.1 | -21.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_hit_04.wav` | ヒット | 0.14 | -21.0 | -21.0 | -2.3 | -2.3 | 0.0 | OK |
| `sfx_hit_heavy_01.wav` | ヒット | 0.26 | -20.0 | -20.0 | -3.4 | -3.4 | 0.0 | OK |
| `sfx_hit_heavy_02.wav` | ヒット | 0.26 | -20.0 | -20.0 | -2.8 | -2.8 | 0.0 | OK |
| `sfx_explosion_small_01.wav` | 爆発 | 0.83 | -13.1 | -13.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_explosion_small_02.wav` | 爆発 | 0.78 | -13.2 | -13.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_explosion_small_03.wav` | 爆発 | 0.85 | -13.1 | -13.0 | -1.6 | -1.5 | 0.0 | OK |
| `sfx_explosion_medium_01.wav` | 爆発 | 1.45 | -11.1 | -11.0 | -1.6 | -1.1 | 0.0 | OK |
| `sfx_explosion_medium_02.wav` | 爆発 | 1.41 | -11.1 | -11.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_explosion_large_01.wav` | 爆発 | 2.17 | -9.7 | -9.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_explosion_large_02.wav` | 爆発 | 2.20 | -9.5 | -9.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_debris_01.wav` | 破片 | 0.50 | -22.2 | -22.0 | -5.7 | -5.2 | 0.5 | OK |
| `sfx_debris_02.wav` | 破片 | 1.00 | -22.0 | -22.0 | -7.2 | -7.2 | 0.5 | OK |
| `sfx_debris_03.wav` | 破片 | 0.78 | -22.0 | -22.0 | -5.2 | -5.1 | 0.5 | OK |
| `sfx_combo_step_01.wav` | 祭り演出 | 0.55 | -20.8 | -20.8 | -4.3 | -4.1 | 0.0 | OK |
| `sfx_combo_step_02.wav` | 祭り演出 | 0.55 | -20.5 | -20.5 | -4.0 | -3.9 | 0.0 | OK |
| `sfx_combo_step_03.wav` | 祭り演出 | 0.55 | -20.3 | -20.2 | -4.3 | -4.3 | 0.0 | OK |
| `sfx_combo_step_04.wav` | 祭り演出 | 0.55 | -20.0 | -20.0 | -4.6 | -4.6 | 0.0 | OK |
| `sfx_combo_step_05.wav` | 祭り演出 | 0.55 | -19.8 | -19.8 | -4.7 | -4.7 | 0.0 | OK |
| `sfx_combo_step_06.wav` | 祭り演出 | 0.55 | -19.5 | -19.5 | -3.4 | -3.0 | 0.0 | OK |
| `sfx_combo_step_07.wav` | 祭り演出 | 0.52 | -19.3 | -19.2 | -2.0 | -1.7 | 0.0 | OK |
| `sfx_combo_step_08.wav` | 祭り演出 | 0.52 | -19.0 | -19.0 | -1.6 | -1.7 | 0.0 | OK |
| `sfx_jingle_kill_01.wav` | 祭り演出 | 1.14 | -16.3 | -16.2 | -2.3 | -2.2 | 0.0 | OK |
| `sfx_jingle_kill_02.wav` | 祭り演出 | 1.62 | -15.6 | -15.5 | -3.6 | -3.4 | 0.0 | OK |
| `sfx_jingle_kill_03.wav` | 祭り演出 | 2.33 | -14.8 | -14.8 | -3.9 | -3.8 | 0.0 | OK |
| `sfx_gauge_full_01.wav` | 祭り演出 | 1.43 | -17.1 | -17.0 | -3.6 | -3.6 | 0.5 | OK |
| `sfx_bomb_matsuri_01.wav` | 爆発 | 5.26 | -9.0 | -9.0 | -1.6 | -1.6 | 0.1 | OK |
| `sfx_bomb_launch_01.wav` | 祭り演出 | 1.45 | -15.0 | -15.0 | -2.6 | -2.6 | 0.1 | OK |
| `sfx_bomb_burst_01.wav` | 爆発 | 3.91 | -9.7 | -9.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_fever_start_01.wav` | 祭り演出 | 2.29 | -14.1 | -14.0 | -2.2 | -2.2 | 0.5 | OK |
| `sfx_weapon_pickup_01.wav` | プレイヤー | 0.68 | -18.0 | -18.0 | -1.6 | -1.7 | 0.0 | OK |
| `sfx_weapon_expire_01.wav` | プレイヤー | 0.84 | -20.0 | -20.0 | -2.1 | -2.0 | 0.1 | OK |
| `sfx_weapon_expire_warn_01.wav` | プレイヤー | 0.18 | -23.0 | -23.0 | -6.6 | -6.6 | 0.0 | OK |
| `sfx_player_hurt_01.wav` | プレイヤー | 0.30 | -16.4 | -16.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_player_hurt_02.wav` | プレイヤー | 0.30 | -16.3 | -16.0 | -1.7 | -1.6 | 0.0 | OK |
| `sfx_player_hurt_03.wav` | プレイヤー | 0.30 | -16.3 | -16.0 | -1.6 | -1.6 | 0.0 | OK |
| `sfx_player_lowhealth_loop_01.wav` | プレイヤー | 1.00 | -22.0 | -22.0 | -5.2 | -5.2 | 0.4 | OK |
| `sfx_player_jump_01.wav` | プレイヤー | 0.32 | -25.0 | -25.0 | -10.7 | -10.7 | 0.1 | OK |
| `sfx_player_land_01.wav` | プレイヤー | 0.19 | -22.2 | -22.0 | -1.7 | -1.6 | 0.1 | OK |
| `sfx_player_land_02.wav` | プレイヤー | 0.19 | -22.1 | -22.0 | -1.6 | -1.6 | 0.1 | OK |
| `sfx_player_footstep_01.wav` | プレイヤー | 0.08 | -28.4 | -28.0 | -1.7 | -1.7 | 0.1 | OK |
| `sfx_player_footstep_02.wav` | プレイヤー | 0.08 | -28.0 | -28.0 | -4.4 | -4.1 | 0.1 | OK |
| `sfx_player_footstep_03.wav` | プレイヤー | 0.08 | -28.0 | -28.0 | -3.9 | -3.9 | 0.1 | OK |
| `sfx_player_footstep_04.wav` | プレイヤー | 0.08 | -28.0 | -28.0 | -4.8 | -4.8 | 0.1 | OK |
| `sfx_player_footstep_05.wav` | プレイヤー | 0.08 | -28.0 | -28.0 | -2.8 | -2.8 | 0.1 | OK |
| `sfx_player_footstep_06.wav` | プレイヤー | 0.08 | -28.0 | -28.0 | -5.9 | -5.9 | 0.2 | OK |
| `sfx_ui_cursor_01.wav` | UI | 0.08 | -26.0 | -26.0 | -5.2 | -5.0 | 0.0 | OK |
| `sfx_ui_select_01.wav` | UI | 0.49 | -22.5 | -22.5 | -8.2 | -8.1 | 0.0 | OK |
| `sfx_ui_back_01.wav` | UI | 0.30 | -24.0 | -24.0 | -5.6 | -5.6 | 0.0 | OK |
| `sfx_event_wave_start_01.wav` | 進行 | 2.18 | -16.0 | -16.0 | -4.2 | -4.2 | 0.0 | OK |
| `sfx_event_boss_appear_01.wav` | 進行 | 4.19 | -13.1 | -13.0 | -2.5 | -2.5 | 0.0 | OK |
| `sfx_event_gameover_01.wav` | 進行 | 3.91 | -16.0 | -16.0 | -6.7 | -6.7 | 0.0 | OK |
| `sfx_event_highscore_01.wav` | 進行 | 2.99 | -16.0 | -16.0 | -1.8 | -1.7 | 0.0 | OK |

## 種類ごとの相対バランス（爆発 > 発射 > ヒット > UI）

| 分類 | 本数 | 最大 M の最小 | 最大 | 平均 |
|---|---|---|---|---|
| 爆発 | 12 | -13.2 | -9.0 | -11.4 |
| 発射 | 16 | -19.1 | -13.5 | -16.1 |
| ヒット | 6 | -21.1 | -20.0 | -20.7 |
| UI | 3 | -26.0 | -22.5 | -24.2 |

各分類の最小値が、一つ下の分類の最大値より大きい（＝どの 2 本を比べても順位が逆転しない）。

## マシンガンの連射（試聴ファイル：`AudioSource/preview/`）

| 連射 | 発数 | 1 発ごとのピークの幅 | RMS の幅 | RMS の標準偏差 | 真のピーク | クリップしたサンプル | 画像 |
|---|---|---|---|---|---|---|---|
| 12 発/秒 | 48 | 0.42 dB | 0.27 dB | 0.10 dB | -1.6 dBTP | 0 | [mg_preview_12rps.png](mg_preview_12rps.png) |
| 15 発/秒 | 60 | 0.44 dB | 0.28 dB | 0.10 dB | -1.5 dBTP | 0 | [mg_preview_15rps.png](mg_preview_15rps.png) |

## 画像

- BGM の波形とスペクトログラム：[title](bgm_title.png)、[battle_normal](bgm_battle_normal.png)、[battle_fever](bgm_battle_fever.png)、[boss](bgm_boss.png)、[result](bgm_result.png)
- ループ継ぎ目：[title](loop_seam_bgm_title.png)、[battle_normal](loop_seam_bgm_battle_normal.png)、[battle_fever](loop_seam_bgm_battle_fever.png)、[boss](loop_seam_bgm_boss.png)、[result](loop_seam_bgm_result.png)、[sfx_weapon_laser_beam_loop_01](loop_seam_sfx_weapon_laser_beam_loop_01.png)、[sfx_player_lowhealth_loop_01](loop_seam_sfx_player_lowhealth_loop_01.png)
- 通常戦闘とフィーバーの調・テンポ：[battle_normal_vs_fever.png](battle_normal_vs_fever.png)
- 効果音の波形とスペクトログラム（分類ごと）：[sfx_debris.png](sfx_debris.png)、[sfx_event.png](sfx_event.png)、[sfx_explosion.png](sfx_explosion.png)、[sfx_fest.png](sfx_fest.png)、[sfx_foley.png](sfx_foley.png)、[sfx_hit.png](sfx_hit.png)、[sfx_loudness_by_category.png](sfx_loudness_by_category.png)、[sfx_player.png](sfx_player.png)、[sfx_shell.png](sfx_shell.png)、[sfx_ui.png](sfx_ui.png)、[sfx_weapon.png](sfx_weapon.png)
