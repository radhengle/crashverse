#!/bin/bash
# Rebuilds every L1 AI model bundle + graded texture. Usage: Tools/Blender/tide/ai/build_all.sh <blender> <crop dir>
# Crops: background-removed goal crops (1024 RGBA) named like the source GLBs, used as the colour reference.
set -e
cd "$(dirname "$0")/../../../.."
B=$1; CROPS=$2; P=Tools/Blender/tide/ai/prep_ai.py; D=$(mktemp -d)
T=Assets/_Project/Resources/Kingdom/Textures
run(){ AI_PREVIEW=$D $B -b --python $P -- Tools/Blender/tide/ai/src/$1.glb $2 $3 "$PWD" 2>&1 | grep -E "AI_PREP|AI_PARTS|Error|Traceback" || true
       python3 Tools/Blender/tide/ai/tex_grade.py $D/$2.glb $T/T_AI_$2.png $CROPS/$1.png 1.2 1.18; }
run main_tower MainTower 30000
AI_TOP=0.68,1.3 run left_tower LeftTower 8000
AI_TOP=0.72,1.3 run right_tower RightTower 8000
AI_MINPART=0.02 run cannon Cannon 20000
AI_MINPART=0.05 AI_PANELS=1 run lantern Lantern 6000
AI_MINPART=0.02 run barrel Barrel 6000
cp $D/*.glb /workspace/i3d/dec/ 2>/dev/null || true
