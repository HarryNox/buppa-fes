"""検証結果から文書を書き出す（verify.py から呼ばれる）。

  docs/audio-list.md            納品ファイルの一覧と用途
  docs/audio-loops.md           BGM のループ点・テンポ・調・継ぎ目の計測
  docs/audio-check/README.md    ラウドネス・ピークの計測表と画像の索引
  docs/credits/audio.md         出典とライセンス
"""
from __future__ import annotations

import os
import re

USE = [
    (r"sfx_weapon_mg_\d+", "マシンガンの発射（5 種。連射時は毎回ランダムに選び、同じ番号を続けない）"),
    (r"sfx_weapon_shotgun_pump", "ショットガンのポンプ（発射の後に任意で）"),
    (r"sfx_weapon_shotgun_\d+", "ショットガンの発射"),
    (r"sfx_weapon_rocket_\d+", "ロケットランチャーの発射（着弾は sfx_explosion_large / medium）"),
    (r"sfx_weapon_laser_beam_loop", "レーザー照射中のループ（押しっぱなしの間ループ再生）"),
    (r"sfx_weapon_laser_\d+", "レーザーの発射（単発）"),
    (r"sfx_weapon_hanabi_burst", "花火砲の着弾・炸裂（パーン＋パチパチ）"),
    (r"sfx_weapon_hanabi_\d+", "花火砲の発射（筒の音＋打ち上げの笛）"),
    (r"sfx_shell", "薬莢の落下（石畳で跳ねる）"),
    (r"sfx_hit_heavy", "ヒット音（デカブツ・ボス用の重い金属音）"),
    (r"sfx_hit_\d+", "ヒット音（ザコ・ダッシュ）"),
    (r"sfx_explosion_small", "ロボ撃破の爆発・小（ザコ）"),
    (r"sfx_explosion_medium", "ロボ撃破の爆発・中（ダッシュ・ロケット着弾）"),
    (r"sfx_explosion_large", "ロボ撃破の爆発・大（デカブツ・ボス）"),
    (r"sfx_debris", "破片の散らばり（爆発の直後に重ねる）"),
    (r"sfx_combo_step", "コンボの段階音（01→08 で上がっていく。8 段目以降は 08 を繰り返す）"),
    (r"sfx_jingle_kill_01", "節目のジングル・小（例：10 KILL!）"),
    (r"sfx_jingle_kill_02", "節目のジングル・中（例：50 KILL!）"),
    (r"sfx_jingle_kill_03", "節目のジングル・大（例：100 KILL!）"),
    (r"sfx_gauge_full", "祭りゲージ満タン"),
    (r"sfx_bomb_matsuri", "祭り爆弾（打ち上げ→大爆発を 1 本にしたもの。炸裂は 1.35 秒）"),
    (r"sfx_bomb_launch", "祭り爆弾の打ち上げだけ（演出と合わせたい場合に分割版を使う）"),
    (r"sfx_bomb_burst", "祭り爆弾の炸裂だけ"),
    (r"sfx_fever_start", "フィーバー突入"),
    (r"sfx_weapon_pickup", "武器箱を拾う"),
    (r"sfx_weapon_expire_warn", "武器の時間切れ間近（残り数秒で繰り返し鳴らす）"),
    (r"sfx_weapon_expire_\d+", "武器の時間切れ（マシンガンに戻る）"),
    (r"sfx_player_hurt", "被弾（3 種）"),
    (r"sfx_player_lowhealth_loop", "体力の低下警告（心音、1.0 秒でループ）"),
    (r"sfx_player_jump", "ジャンプ"),
    (r"sfx_player_land", "着地"),
    (r"sfx_player_footstep", "足音（6 種、砂利）"),
    (r"sfx_ui_cursor", "UI カーソル移動"),
    (r"sfx_ui_select", "UI 決定"),
    (r"sfx_ui_back", "UI 戻る"),
    (r"sfx_event_wave_start", "ウェーブ開始"),
    (r"sfx_event_boss_appear", "ボス登場"),
    (r"sfx_event_gameover", "ゲームオーバー"),
    (r"sfx_event_highscore", "ハイスコア更新"),
]
BGM_USE = {
    "title": "タイトル画面",
    "battle_normal": "通常戦闘",
    "battle_fever": "フィーバー中（通常戦闘と同じ曲・同じ調・同じ 40 小節）",
    "boss": "ボス戦",
    "result": "リザルト画面",
}
CAT_JA = {"foley": "操作音", "weapon": "発射", "explosion": "爆発", "hit": "ヒット", "ui": "UI", "shell": "薬莢", "debris": "破片",
          "fest": "祭り演出", "player": "プレイヤー", "event": "進行"}


def use_of(name: str) -> str:
    for pat, txt in USE:
        if re.match(pat, name):
            return txt
    return ""


def _w(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w") as f:
        f.write(text)


def write_all(root: str, man: dict, res: dict) -> None:
    docs = os.path.join(root, "docs")
    sfx = res["sfx"]
    bgm = res["bgm"]

    # ------------------------------------------------ 一覧
    L = ["# 音素材一覧（本番用）", "",
         "置き場所：`Assets/_Project/Audio/Library/`（ゲームの仮音 `Assets/_Project/Audio/` 直下とは別）。",
         "再生成：`python3 AudioSource/build.py`（検証と本文書の更新は `python3 AudioSource/verify.py`）。", "",
         "## 命名規則", "",
         "- BGM：`bgm_<場面>.ogg`（ステレオ、Vorbis q8、ファイル全体がループ）",
         "- 効果音：`sfx_<分類>_<名前>_<2 桁の番号>.wav`（44.1 kHz / 16 bit / モノラル）。番号はバリエーション。"
         "1 種しか無いものも `_01` を付ける。ループ素材は名前に `_loop` を含む。",
         "- 分類：`weapon` 武器 / `shell` 薬莢 / `hit` ヒット / `explosion` 爆発 / `debris` 破片 / "
         "`combo` `jingle` `gauge` `bomb` `fever` 祭り演出 / `player` プレイヤー / `ui` UI / `event` 進行", "",
         f"## BGM（{len(bgm)} 曲）", "",
         "| ファイル | 用途 | テンポ | 小節 | 長さ | ループ |", "|---|---|---|---|---|---|"]
    for r in bgm:
        L.append(f"| `{r['file']}` | {BGM_USE[r['key']]} | {r['bpm']:g} BPM | {r['bars']} | {r['seconds']:.2f} 秒 | "
                 f"全体（0〜{r['samples']} サンプル） |")
    L += ["", f"## 効果音（{len(sfx)} ファイル）", "",
          "| ファイル | 分類 | 用途 | 長さ | ループ |", "|---|---|---|---|---|"]
    for r in sfx:
        L.append(f"| `{r['file']}` | {CAT_JA.get(r['category'], r['category'])} | {use_of(r['file'][:-4])} | "
                 f"{r['seconds']:.2f} 秒 | {'ループ' if r['loop'] else '—'} |")
    L += ["", "## 依頼項目との対応", "",
          "| 依頼項目 | ファイル |", "|---|---|"]
    req = [
        ("BGM タイトル", "bgm_title.ogg"), ("BGM 通常戦闘", "bgm_battle_normal.ogg"),
        ("BGM フィーバー", "bgm_battle_fever.ogg"), ("BGM ボス戦", "bgm_boss.ogg"), ("BGM リザルト", "bgm_result.ogg"),
        ("マシンガン（3 種以上）", "sfx_weapon_mg_01〜05"), ("ショットガン", "sfx_weapon_shotgun_01〜03（＋pump_01）"),
        ("ロケット", "sfx_weapon_rocket_01〜02"), ("レーザー", "sfx_weapon_laser_01〜03（＋beam_loop_01）"),
        ("花火砲", "sfx_weapon_hanabi_01〜02（＋hanabi_burst_01〜03）"), ("薬莢の落下", "sfx_shell_01〜04"),
        ("着弾・ヒット音（複数）", "sfx_hit_01〜04、sfx_hit_heavy_01〜02"),
        ("ロボ撃破の爆発（小・中・大）", "sfx_explosion_small_01〜03 / medium_01〜02 / large_01〜02"),
        ("破片の散らばり", "sfx_debris_01〜03"), ("コンボの段階音", "sfx_combo_step_01〜08"),
        ("節目のジングル", "sfx_jingle_kill_01〜03"), ("祭りゲージ満タン", "sfx_gauge_full_01"),
        ("祭り爆弾", "sfx_bomb_matsuri_01（分割版 sfx_bomb_launch_01 / sfx_bomb_burst_01）"),
        ("フィーバー突入", "sfx_fever_start_01"), ("武器を拾う", "sfx_weapon_pickup_01"),
        ("武器の時間切れ", "sfx_weapon_expire_01（予告 sfx_weapon_expire_warn_01）"), ("被弾", "sfx_player_hurt_01〜03"),
        ("体力の低下警告", "sfx_player_lowhealth_loop_01"), ("ジャンプ・着地", "sfx_player_jump_01 / sfx_player_land_01〜02"),
        ("足音", "sfx_player_footstep_01〜06"), ("UI 決定・カーソル移動", "sfx_ui_select_01 / sfx_ui_cursor_01（＋ui_back_01）"),
        ("ウェーブ開始", "sfx_event_wave_start_01"), ("ボス登場", "sfx_event_boss_appear_01"),
        ("ゲームオーバー", "sfx_event_gameover_01"), ("ハイスコア更新", "sfx_event_highscore_01"),
    ]
    for a, b in req:
        L.append(f"| {a} | `{b}` |")
    L += ["", "## 統合時の目安", "",
          "- 効果音は種類ごとの相対音量を揃えて納品しているので、AudioSource の volume は基本 1.0 のまま、"
          "全体はミキサーのグループ（BGM / SFX / UI）で調整する。",
          "- マシンガンは 01〜05 から毎回ランダムに選び（直前と同じ番号を避ける）、pitch を ±3% 程度揺らすとさらに自然。",
          "- 爆発は `sfx_explosion_*` と `sfx_debris_*` を同時に鳴らすと破片が飛び散る感じが出る。",
          "- BGM の切り替え（通常戦闘⇔フィーバー）は `docs/audio-loops.md` の「切り替え」を参照。", ""]
    _w(os.path.join(docs, "audio-list.md"), "\n".join(L))

    # ------------------------------------------------ ループ
    bp = res["battle_pair"]
    L = ["# BGM のループ情報", "",
         "すべての BGM はファイル全体がそのままループする（ループ開始 = 0 サンプル、ループ終端 = ファイルの末尾）。"
         "Unity では AudioSource.loop = true だけでよい。ogg の Vorbis コメントにも `LOOPSTART` / `LOOPLENGTH`"
         "（サンプル単位）を入れてある。", "",
         "| ファイル | テンポ | 拍子 | 小節 | 1 小節（サンプル） | ループ開始 | ループ終端（＝長さ） | 秒 |",
         "|---|---|---|---|---|---|---|---|"]
    for r in bgm:
        L.append(f"| `{r['file']}` | {r['bpm']:g} BPM | {r['beats_per_bar']}/4 | {r['bars']} | "
                 f"{r['samples'] // r['bars']} | 0 | {r['samples']} | {r['seconds']:.4f} |")
    L += ["", "## 継ぎ目の連続性（ogg をデコードした結果で計測）", "",
          "曲は「円環」として作っている：ループ末尾からはみ出す音（残響・ディレイ・音の余韻）は先頭に回り込ませて足し、"
          "コンプ・リミッタ・フィルタのように状態を持つ処理は 3 周並べて中央の 1 周を切り出した。"
          "このため継ぎ目は曲の途中のどこと比べても特別な場所にならない。下の表は、継ぎ目（末尾→先頭）の値が"
          "曲全体の分布の何パーセンタイルにあたるかを示す（99.9 未満なら、普段の音の動きの範囲内）。", "",
          "| ファイル | デコード後の長さ | 隣接差 継ぎ目 / 曲中 99.9% | 百分位 | 2 次予測残差 継ぎ目 / 99.9% | 百分位 | 8 kHz 以上 5 ms 窓 継ぎ目 / 中央値 | 百分位 | 画像 |",
          "|---|---|---|---|---|---|---|---|---|"]
    for r in bgm:
        s = r["seam"]
        L.append(f"| `{r['file']}` | {r['decoded_samples']} | {s['seam_step']:.4f} / {s['step_p999']:.4f} | "
                 f"{s['step_pct']:.1f} | {s['seam_resid']:.4f} / {s['resid_p999']:.4f} | {s['resid_pct']:.1f} | "
                 f"{s['seam_hf_db']:.1f} / {s['hf_p50_db']:.1f} dB | {s['hf_pct']:.1f} | "
                 f"[seam](audio-check/loop_seam_bgm_{r['key']}.png) |")
    for r in sfx:
        if r["loop"]:
            s = r["seam"]
            L.append(f"| `{r['file']}`（効果音） | {r['samples']} | {s['seam_step']:.4f} / {s['step_p999']:.4f} | "
                     f"{s['step_pct']:.1f} | {s['seam_resid']:.4f} / {s['resid_p999']:.4f} | {s['resid_pct']:.1f} | "
                     f"{s['seam_hf_db']:.1f} / {s['hf_p50_db']:.1f} dB | {s['hf_pct']:.1f} | "
                     f"[seam](audio-check/loop_seam_{r['file'][:-4]}.png) |")
    L += ["", "8 kHz 以上の 5 ms 窓の値が高めに出る曲があるのは、継ぎ目＝1 小節目の頭で、クラッシュ・太鼓・キックが"
          "鳴り始める位置だから（楽器の立ち上がりであってクリックではない）。クリックの検出には、1 サンプル単位の"
          "隣接差と 2 次予測残差を使い、どちらも 99.9 パーセンタイル未満を合格とした。", "",
          "### ogg 化で継ぎ目だけ音質が落ちていないか（対照実験）", "",
          "原音を半周ずらしてもう一度符号化し、継ぎ目とまったく同じ音が「ファイルの真ん中」にある場合と、"
          "継ぎ目の前後 1024 サンプルの SNR（原音とデコード結果の差）を比べた。差が 1.5 dB 以内なら合格。"
          "参考に、ほかの全小節頭の SNR の最小値も載せる（音の中身によって SNR は変わるので、判定には使わない）。", "",
          "| ファイル | 継ぎ目の前 SNR | 対照 | 継ぎ目の後 SNR | 対照 | 他の小節頭の最小（前 / 後） |",
          "|---|---|---|---|---|---|"]
    for r in bgm:
        c = r["codec_seam"]
        L.append(f"| `{r['file']}` | {c['snr_seam_before_db']:.1f} dB | {c['snr_control_before_db']:.1f} dB | "
                 f"{c['snr_seam_after_db']:.1f} dB | {c['snr_control_after_db']:.1f} dB | "
                 f"{c['snr_others_before_min_db']:.1f} / {c['snr_others_after_min_db']:.1f} dB |")
    L += ["", "## テンポと調（デコード結果から推定）", "",
          "| ファイル | 設定テンポ | 推定テンポ | 拍頭のずれ | 推定した調（相関） | 次点 |", "|---|---|---|---|---|---|"]
    for r in bgm:
        L.append(f"| `{r['file']}` | {r['bpm']:g} | {r['tempo_est']:.2f} | {r['beat_phase_ms']:+.1f} ms | "
                 f"{r['key_est']}（{r['key_r']:.3f}） | {r['key_2nd']}（{r['key2_r']:.3f}） |")
    L += ["", "## 通常戦闘とフィーバーの切り替え", "",
          f"- 調：どちらも **{bp['key_normal']} / {bp['key_fever']}**（音高クラス分布のコサイン類似度 {bp['chroma_cosine']:.3f}）。"
          "コード進行・旋律・小節数（40 小節）は同一。",
          f"- テンポ：通常 {bp['bpm_normal']:g} BPM（1 小節 {bp['samples_per_bar'][0]} サンプル）、"
          f"フィーバー {bp['bpm_fever']:g} BPM（1 小節 {bp['samples_per_bar'][1]} サンプル）。どちらも 1 小節がちょうど整数サンプル。",
          f"- 拍頭：どちらもサンプル 0 が 1 小節目の 1 拍目（推定のずれ {bp['phase_ms'][0]:+.1f} ms / {bp['phase_ms'][1]:+.1f} ms）。",
          "- 同じ小節位置へ切り替える式（再生位置はサンプル単位）：", "",
          "  ```", f"  フィーバーへ：pos_fever  = round(pos_normal × {bp['samples_per_bar'][1]} / {bp['samples_per_bar'][0]})",
          f"  通常へ戻す：pos_normal = round(pos_fever × {bp['samples_per_bar'][0]} / {bp['samples_per_bar'][1]})", "  ```", "",
          "  拍の上で切り替えるなら、次の拍頭（通常は 17640 サンプルごと、フィーバーは 15750 サンプルごと）まで待ってから、"
          "上の式で求めた位置から新しい曲を始め、古い曲を 0.1〜0.2 秒でフェードアウトする（AudioSettings.dspTime で予約すると正確）。",
          "- 曲の構成（小節番号は 0 始まり）：A 0-7 囃子リフ / B 8-15 平歌 / C 16-23 サビ / D 24-31 太鼓の見せ場 / E 32-39 最後のサビ（39 の太鼓フィルで A に戻る）。",
          "", "画像：[battle_normal_vs_fever.png](audio-check/battle_normal_vs_fever.png)", ""]
    _w(os.path.join(docs, "audio-loops.md"), "\n".join(L))

    # ------------------------------------------------ 計測表
    L = ["# 音素材の計測結果", "",
         "`python3 AudioSource/verify.py` が出力。計測は ffmpeg の `ebur128=peak=true+sample`。"
         "効果音は末尾に 0.5 秒の無音を足して測る（短い音でも 400 ms 窓のモーメンタリ値が出るように）。", "",
         f"判定：{'**すべて基準内**' if not res['fails'] else '**基準外あり**：' + ' / '.join(res['fails'])}", "",
         "## BGM（基準：統合ラウドネス -16 ± 0.5 LUFS、真のピーク ≤ -1.0 dBTP）", "",
         "| ファイル | 統合 (LUFS) | LRA (LU) | 真のピーク (dBTP) | サンプルピーク (dBFS) | 判定 |", "|---|---|---|---|---|---|"]
    for r in bgm:
        f = r["ff"]
        ok = abs(f["I"] + 16) <= 0.5 and f["true_peak"] <= -1.0
        L.append(f"| `{r['file']}` | {f['I']:.1f} | {f['LRA']:.1f} | {f['true_peak']:.1f} | {f['sample_peak']:.1f} | {'OK' if ok else 'NG'} |")
    L += ["", "## 効果音（基準：サンプルピーク・真のピークとも ≤ -1.0 dBFS）", "",
          "「最大 M」は最大モーメンタリ・ラウドネス（400 ms 窓）。種類ごとの相対バランスはこの値で揃えた。", "",
          "| ファイル | 分類 | 長さ (秒) | 最大 M (LUFS) | 目標 | サンプルピーク | 真のピーク | 頭の無音 (ms) | 判定 |",
          "|---|---|---|---|---|---|---|---|---|"]
    for r in sfx:
        f = r["ff"]
        ok = f["sample_peak"] <= -1.0 and f["true_peak"] <= -1.0
        L.append(f"| `{r['file']}` | {CAT_JA.get(r['category'], r['category'])} | {r['seconds']:.2f} | {f['M_max']:.1f} | "
                 f"{r['target_lufs_m']:.1f} | {f['sample_peak']:.1f} | {f['true_peak']:.1f} | {r['lead_silence_ms']:.1f} | {'OK' if ok else 'NG'} |")
    b = res["balance"]
    L += ["", "## 種類ごとの相対バランス（爆発 > 発射 > ヒット > UI）", "",
          "| 分類 | 本数 | 最大 M の最小 | 最大 | 平均 |", "|---|---|---|---|---|"]
    for c in ("explosion", "weapon", "hit", "ui"):
        L.append(f"| {CAT_JA[c]} | {b[c]['n']} | {b[c]['min']:.1f} | {b[c]['max']:.1f} | {b[c]['mean']:.1f} |")
    L += ["", "各分類の最小値が、一つ下の分類の最大値より大きい（＝どの 2 本を比べても順位が逆転しない）。", "",
          "## マシンガンの連射（試聴ファイル：`AudioSource/preview/`）", "",
          "| 連射 | 発数 | 1 発ごとのピークの幅 | RMS の幅 | RMS の標準偏差 | 真のピーク | クリップしたサンプル | 画像 |",
          "|---|---|---|---|---|---|---|---|"]
    for k, m in res["mg_preview"].items():
        L.append(f"| {k} 発/秒 | {m['shots']} | {m['peak_spread']:.2f} dB | {m['rms_spread']:.2f} dB | {m['rms_std']:.2f} dB | "
                 f"{m['true_peak']:.1f} dBTP | {m['clipped_samples']} | [mg_preview_{k}rps.png](mg_preview_{k}rps.png) |")
    L += ["", "## 画像", "",
          "- BGM の波形とスペクトログラム：" + "、".join(f"[{r['key']}](bgm_{r['key']}.png)" for r in bgm),
          "- ループ継ぎ目：" + "、".join(f"[{r['key']}](loop_seam_bgm_{r['key']}.png)" for r in bgm)
          + "、" + "、".join(f"[{r['file'][:-4]}](loop_seam_{r['file'][:-4]}.png)" for r in sfx if r["loop"]),
          "- 通常戦闘とフィーバーの調・テンポ：[battle_normal_vs_fever.png](battle_normal_vs_fever.png)",
          "- 効果音の波形とスペクトログラム（分類ごと）：" + "、".join(
              f"[{n}]({n})" for n in sorted(x for x in os.listdir(os.path.join(docs, "audio-check")) if x.startswith("sfx_") and x.endswith(".png"))),
          ""]
    _w(os.path.join(docs, "audio-check", "README.md"), "\n".join(L))

    # ------------------------------------------------ クレジット
    L = ["# 音素材の出典とライセンス", "",
         "| ファイル | 作者 | 作り方 | ライセンス |", "|---|---|---|---|",
         "| `Assets/_Project/Audio/Library/bgm_*.ogg`（5 曲） | このプロジェクト | `AudioSource/build.py` で合成"
         "（numpy / scipy による発振器・物理モデル・ノイズの合成と自作の譜面） | プロジェクト自作（第三者の権利なし） |",
         f"| `Assets/_Project/Audio/Library/sfx_*.wav`（{len(sfx)} ファイル） | このプロジェクト | 同上 | プロジェクト自作（第三者の権利なし） |",
         "", "外部の音素材（録音・サンプル・楽曲）は一切使っていない。CC0 素材も未使用。",
         "旋律・コード進行はこのプロジェクトのために書いたもの。和楽器（太鼓・締太鼓・当たり鉦・篠笛・三味線・琴）も"
         "すべて数式による合成音。",
         "", "使用したソフトウェア（音には権利が及ばない道具）：Python、numpy、scipy、ffmpeg（libvorbis で ogg に符号化）。", ""]
    _w(os.path.join(docs, "credits", "audio.md"), "\n".join(L))
