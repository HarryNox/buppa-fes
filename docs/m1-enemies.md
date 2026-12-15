# M1 敵側：敵 4 種・ボス・ウェーブの難度曲線

ROADMAP M1 の「1. ウェーブ制の完成」「3. 敵 4 種」と M2 の「2. 敵モデル」（本番モデルの組み込み）の記録。

## 敵

| 種類 | 体力 | 速さ (m/s) | 体当たり | 動き | 倒すと |
|---|---|---|---|---|---|
| ザコ | 2 | 3.4 | 8 | まっすぐ歩いて寄る。4 色（パレット差し替え）。風車が回る | 本番の破片が飛ぶ |
| ダッシュ | 3 | 4.6 | 11 | 12 m 以内で 0.6 秒ため → 15 m/s で 1 秒突進 → 0.8 秒硬直。車輪で走る | 破片 |
| デカブツ | 18 | 1.9 | 15 | 遅くて重い（ノックバック 0.2 倍）。小さい敵を押しのけて歩く。太鼓を叩く | 0.12 秒後に半径 5.5 m・6 ダメージで爆発し、周りを巻き込む（連鎖する） |
| ボス（山車ロボ） | 150（2 体目 240、3 体目 330 …） | 1.5 | 22 | 門を通れないので空から降る：着地点に赤い警告の輪 1.7 秒 → 落下 → 着地の衝撃波で周りを吹き飛ばす。ノックバックなし | 二次爆発 6 回 → 1.15 秒後に半径 11 m の大爆発（40 ダメージ）。破片 3 セット |

- 数値は `SwarmSettings.Default`（`EnemySwarm.cs`）と `EnemyKindStats`（`EnemyKinds.cs`）にある。
- 描画は GPU インスタンシング（`EnemyRenderer`）。FBX の階層を起動時に読み、部位ごとに関節で回す（`EnemyRig` / `EnemyPose`）。敵 1 体ごとの GameObject はない。
- 破片は `Enemy_*_Debris.fbx` の部品をリングバッファで飛ばす（`DebrisSystem`、上限 900 個）。

## 武器・祭り爆弾向けの API（`EnemySystem`）

```csharp
// 半径内にダメージ。中心で damage、縁で damage * edgeScale。knockback は中心から外向き (m/s)
AreaHit DamageInRadius(Vector3 center, float radius, float damage, float knockback = 0f, float edgeScale = 0.5f);
// 半径内を外向きに押すだけ（ダメージなし）。押した数を返す
int KnockbackInRadius(Vector3 center, float radius, float speed);
// 貫通する線（レーザー）。各敵の当たり球を halfWidth だけ太らせて線分と交差判定、全員に満額
AreaHit DamageAlongLine(Vector3 origin, Vector3 direction, float length, float halfWidth, float damage, float knockback = 0f);
// ショットガンの円錐。銃口で nearDamage、range で farDamage。撃った向きに扇状に押す
AreaHit DamageInCone(Vector3 origin, Vector3 direction, float range, float halfAngleDeg,
                     float nearDamage, float farDamage, float nearPush = 0f, float farPush = 0f);
// 祭り爆弾：地上の全員にダメージ（まだ空にいるボスは除く）。from から外向きに押す
AreaHit DamageAll(float damage, Vector3 from, float knockback = 0f);
// 広がる爆風の前線。BeginStrike で 1 回分の id を取り、半径を広げながら毎フレーム Sweep を呼ぶ。
// 各敵は 1 回の strike につき 1 度だけ当たる
int     BeginStrike();
AreaHit Sweep(int strike, Vector3 from, float radius, float damage, float knockback = 0f);

readonly struct AreaHit { int Hit; int Killed; }
```

- 命中・撃破の演出（白フラッシュ・破片・爆発・ヒットストップ）はすべて `EnemySystem` 側が出す。1 フレームの演出数には上限があるので、100 体まとめて倒しても重くならない。
- 撃破された敵も吹き飛ぶ：とどめの一撃の押し（`killFling` 0.7 倍、重さに応じて減る）を破片が受け継ぎ、少し浮き上がって飛ぶ。
- **祭り爆弾とボス：** `DamageAll` / `Sweep` は、ボスにだけ生のダメージではなく最大体力の 35% を与える（`bossMassDamageFraction`）。1 発では倒れず、3 発目で倒れる。体力が減っていれば、とどめになることはある。ロケットなどの範囲武器は普通のダメージ。
- 重い敵ほど押されにくい（`EnemyKindStats.KnockbackScale`：ダッシュ 0.8、デカブツ 0.2、ボス 0）。
- 武器側では、ロケット・花火は `BlastSettings.Apply` → `DamageInRadius`、ショットガンは `DamageInCone`、レーザーは `DamageAlongLine`、祭り爆弾は `BombStrike` → `BeginStrike` / `Sweep` を使う。M1 途中の暫定コード `EnemyQueries` / `AreaAttack` は削除した。
- そのほか：`Spawn(EnemyKind kind, Vector3 position, int variant = 0, int tag = 0, bool puff = true, float speedScale = 1f, float hpScale = 1f)`、イベント `EnemyKilled`（`EnemyKilledInfo.Kind` 付き）・`EnemyHit`・`BossLanded(Vector3)`・`BossDefeated(Vector3)`、`WaveSpawner.BossIncoming(int wave)`。
- テストは `Tests/PlayMode/EnemyApiTests.cs`。

## ウェーブ

`WaveSettings.Default`（`WaveDirector.cs`）：

- 出現場所：アリーナの門 8 か所の外にある出現点（`ArenaLayout.Spawn`、中心から約 46 m）。群れごとに門を 1 つ選び、プレイヤーが立っている門は避けて反対側を使う。敵は参道に沿って歩いて入り（`EnemySwarm` の `Entering`。参道の中心線から ±2.2 m を外れない）、柵（半径 27 m）の内側に入ってからは今までどおりプレイヤーを追う。参道の幅 ±2.6 m に屋台などの当たり判定がないことはレイキャストで確認した。広場（半径 28 m）の中には何も立っていないので、敵が屋台をすり抜けることはない。
- ウェーブ n のザコ数は 26 + 16(n−1)。ダッシュはウェーブ 2 から 4 + 5(n−2)。デカブツはウェーブ 3 から 1 + (n−3)、最大 10。
- 4 ウェーブごとにボス。ボスのウェーブは護衛が半分で、開始 2.5 秒後に降ってくる。
- 1 ウェーブごとに、歩く速さが +8%（最大 1.9 倍）、体当たりダメージが +10%（最大 3 倍）になる。体当たりダメージの上昇は、撃破ごとの体力回復（+0.5）に負けないようにするため。
- ウェーブが終わると「WAVE CLEAR!」が出て、3.5 秒の小休止。ボスが降るときは「!! BOSS !!」が出る。
- ボスの体当たりは、ウェーブによる強化を受けない（常に 22）。
- **BGM の優先順位は、ボス ＞ フィーバー ＞ 通常戦闘。** ボスが降り始めたら（`WaveSpawner.BossIncoming`）ボス曲に切り替え、最後のボスが倒れたら、フィーバー中ならフィーバー版、そうでなければ戦闘曲に戻す（`FestivalDirector`）。ボス戦中にフィーバーが始まっても、連射アップと金色の画面は入るが、曲はボス曲のまま。

> **注意：** `WaveSettings` と `SwarmSettings` はシーンにシリアライズされる。`Default` を変えたら `BuppaFes > Rebuild Game Scene` を実行しないとゲームに反映されない。

## 難度曲線の実測（自動ボット）

`Tests/PlayMode/DifficultyBotTests.cs`（`[Explicit]`）で測った。

- ボットの動き：毎秒 300° で一番近い敵（突進中の敵を優先）へ向き、±1.2° のぶれをつけてマシンガンを撃ち続ける。迫る敵からは引き、ときどき横に動き、柵には寄らない。
- 速さはプレイヤーの 0.9 倍。武器箱・祭り爆弾はまだないので、マシンガンだけで遊ぶ。
- 時間は 1/60 秒固定のフレームで数えた「プレイヤーが体感する時間」で、ヒットストップの停止も含む。

```sh
unity command test run --mode playmode --include-explicit true --filter DifficultyBot --async-tests true --timeout 3600
# 結果は Logs/balance.txt
```

最終設定での 8 回（2026-12-16）：

| 回 | 死亡時刻 | 到達ウェーブ | 撃破 | ボス撃破 |
|---|---|---|---|---|
| 1 | 4.64 分 | 9 | 701 | 2/2 |
| 2 | 4.85 分 | 9 | 718 | 2/2 |
| 3 | 4.54 分 | 9 | 715 | 2/2 |
| 4 | 4.69 分 | 9 | 707 | 2/2 |
| 5 | 5.64 分 | 10 | 897 | 2/2 |
| 6 | 5.58 分 | 10 | 899 | 2/2 |
| 7 | 5.61 分 | 10 | 924 | 2/2 |
| 8 | 4.65 分 | 9 | 717 | 2/2 |
| **平均** | **5.03 分** | | | |

- 各ウェーブの長さ（小休止込み）はおよそ 12, 17, 25, 32, 35, 44, 49, 51, 55 秒。
- 被弾の内訳はザコ 4 割・ダッシュ 5 割・デカブツとボス 1 割。

調整の経緯：

| 設定 | 平均 | 回数 |
|---|---|---|
| 最初の値 | 8.4 分 | 5 回 |
| 体当たりダメージの上昇なし | 8 分前後 | 5 回 × 2 |
| ダメージ +12%/ウェーブ、速さ +10%/ウェーブ | 4.5 分 | 5 回 |
| ダメージ +10%/ウェーブ、速さ +10%/ウェーブ | 3.6 分 | 5 回 |
| 最終（ダメージ +10%、速さ +8%、ダッシュ +5 体/ウェーブ） | 5.0 分 | 8 回 |

5 回では ±1 分ほどぶれるため、最終設定は 8 回で確かめた。

## 性能

エディタ（バッチモード、Apple M4）での実測：

- 敵 120〜140 体（4 種まぜ）とボスを相手に連射し続けて、約 117〜150 fps。CPU フレーム時間は 8 ms。
- 描画はドローコール 651、バッチ 424。
- 敵側（`EnemySystem` / `EnemySwarm` / `DebrisSystem` / `EnemyRenderer`）は、プレイ中に毎フレーム GC 確保をしない（プロファイラで確認）。

## M1 の他の作業への申し送り

- **体力回復：** 撃破ごとに +0.5 回復する。範囲武器でまとめて倒すと回復も一気に増え、ラン時間が延びる。武器が入ったらボットで測り直し、`healPerKill` か `DamagePerWave` で詰める。
- **ヒットストップ：** `EnemySystem` が撃破時に要求する。範囲武器で大量に倒しても、`HitStopController` の最小間隔で間引かれる。
- **既存の小さな GC 確保：** M0 からある `PlayerInputReader.Update`（72 B/フレーム）と `Hud.Update`（24 B/フレーム）は、毎フレームわずかに GC 確保している。今回は触っていない。
