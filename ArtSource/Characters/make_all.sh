#!/bin/sh
# 敵・武器のモデルを作り直し、検査し、プレビュー画像を描く（全部で 3〜5 分）。
#   tako queue --label "buppa art" sh ArtSource/Characters/make_all.sh
# 引数はプレビュー描画にそのまま渡す（例: --only enemy_zako,weapon_laser）。
set -e
B=/Applications/Blender.app/Contents/MacOS/Blender
cd "$(dirname "$0")/../.."
"$B" -b --factory-startup --python-exit-code 1 -P ArtSource/Characters/build_all.py
"$B" -b --factory-startup --python-exit-code 1 -P ArtSource/Characters/verify.py
python3 ArtSource/Characters/fbx_inspect.py
"$B" -b --factory-startup --python-exit-code 1 -P ArtSource/Characters/render_previews.py -- "$@"
echo "[make_all] done"
