#!/usr/bin/env bash
# お手本の形式仕様（Quint）を検査する。
#
# 1. 3つのお手本の docs/workflows/（ワークフローの文書と形式仕様）が同じ内容かを確かめる。
#    文書と仕様は言語によらないので、3つとも同じものを置いている。
# 2. 各 .qnt の見出しのコメントに書いた検査のコマンド（`//   quint typecheck|test|run ...` の行）を、
#    そのまま仕様のフォルダーで実行する。見出しに書いたコマンドが、そのまま動くことも確かめる。
#
# 使い方:
#   scripts/check-specs.sh               Node.js が必要（npx で Quint を取ってくる）
#   QUINT=quint scripts/check-specs.sh   入れてある quint を使う
set -euo pipefail
cd "$(dirname "$0")/.."

quint="${QUINT:-npx --yes @informalsystems/quint@0.35.0}"
status=0

base=plugins/sstack-typescript/skills/sstack-typescript/examples/order-taking/docs/workflows
for other in \
  plugins/sstack-fsharp/skills/sstack-fsharp/examples/order-taking/docs/workflows \
  plugins/sstack-csharp/skills/sstack-csharp/examples/order-taking/docs/workflows; do
  if ! diff -r "${base}" "${other}" >/dev/null; then
    echo "お手本の docs/workflows がずれている: ${other}（${base} と同じにする）" >&2
    diff -r "${base}" "${other}" >&2 || true
    status=1
  fi
done

shopt -s nullglob
specs=("${base}"/*.qnt)
if [ "${#specs[@]}" -eq 0 ]; then
  echo "形式仕様がない: ${base}/*.qnt" >&2
  exit 1
fi

for spec in "${specs[@]}"; do
  dir="$(dirname "${spec}")"
  file="$(basename "${spec}")"
  # 見出しの「//   quint <typecheck|test|run> <ファイル>.qnt ...」の行だけを拾う
  commands="$(sed -nE 's#^//   quint ((typecheck|test|run) [a-z0-9-]+\.qnt.*)$#\1#p' "${spec}")"
  if [ -z "$commands" ]; then
    echo "見出しに検査のコマンド（//   quint typecheck|test|run ...）がない: ${spec}" >&2
    status=1
    continue
  fi
  for kind in typecheck test run; do
    if ! printf '%s\n' "$commands" | grep -q "^${kind} ${file}"; then
      echo "見出しに「quint ${kind} ${file}」がない: ${spec}" >&2
      status=1
    fi
  done
  while IFS= read -r command; do
    echo "== (${dir}) quint ${command}"
    # 標準入力を渡さない（コマンドの一覧を読んでいるループの入力を、quint や npx に読ませない）
    # shellcheck disable=SC2086  # フラグを単語に分けて渡す
    if ! (cd "${dir}" && $quint ${command} < /dev/null); then
      echo "失敗: quint ${command}（${spec}）" >&2
      status=1
    fi
  done <<< "$commands"
done

exit "$status"
