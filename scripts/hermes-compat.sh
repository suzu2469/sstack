#!/usr/bin/env bash
# Claude Code 以外のエージェント（Hermes Agent など）でもスキルを使えるように保つ。
#
# 1. agents/*-reviewer.md を、対応するレビュー用スキルの references/reviewer-agent.md に写す。
#    Hermes などはスキルのフォルダーの中しか読めず、plugins/*/agents/ を見ないため。
# 2. 各 SKILL.md の description の1行目（Hermes のスキル一覧に出る短い説明）が
#    56文字以内かを確かめる。Hermes は一覧の説明を60文字で切るため。
#
# 使い方:
#   scripts/hermes-compat.sh          写しを更新し、description を確かめる
#   scripts/hermes-compat.sh --check  何も書き換えず、ずれがあれば終了コード 1（CI 用）
set -euo pipefail
cd "$(dirname "$0")/.."

check=0
[ "${1:-}" = "--check" ] && check=1
status=0

for agent in plugins/*/agents/*-reviewer.md; do
  plugin_dir="${agent%/agents/*}"
  name="$(basename "$agent" .md)"
  skill_dir="$plugin_dir/skills/${name%er}"   # sstack-ts-reviewer -> sstack-ts-review
  if [ ! -d "$skill_dir" ]; then
    echo "対応するレビュー用スキルがない: $agent -> $skill_dir" >&2
    status=1
    continue
  fi
  copy="$skill_dir/references/reviewer-agent.md"
  if cmp -s "$agent" "$copy"; then
    continue
  fi
  if [ "$check" = 1 ]; then
    echo "写しがずれている: ${copy}（scripts/hermes-compat.sh を実行する）" >&2
    status=1
  else
    mkdir -p "$skill_dir/references"
    cp "$agent" "$copy"
    echo "更新: $copy"
  fi
done

max=56
for skill in plugins/*/skills/*/SKILL.md; do
  first="$(awk '/^description: *>/ { getline; sub(/^ +/, ""); print; exit }' "$skill")"
  if [ -z "$first" ]; then
    echo "description が「description: >」の形でない: $skill" >&2
    status=1
  elif [ "$(printf '%s' "$first" | wc -m | tr -d ' ')" -gt "$max" ]; then
    echo "description の1行目が${max}文字を超えている: $skill: $first" >&2
    status=1
  fi
done

exit "$status"
