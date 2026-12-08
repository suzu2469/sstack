#!/usr/bin/env bash
# sstack ルールの簡易チェック（TypeScript、PostToolUse フック）
# 編集された .ts / .tsx ファイルを grep で調べ、違反の疑いがあればエージェントに伝える。
# 正確な判定ではないので、最終的な判断はエージェントとレビューに任せる。
# プロジェクトに ESLint や dependency-cruiser の設定があれば、そちらの結果を優先する。
#
# 設定（環境変数）:
#   SSTACK_DOMAIN_PATH_PATTERN  ドメイン層とみなすパスの正規表現（既定: [/\\]domain[/\\]）
#   SSTACK_COMMON_MAX_LINES     common のファイルの行数の目安（既定: 300）
#   SSTACK_HOOK_DISABLED=1      チェックを無効にする
# 特定の行を対象外にするには、その行に「// sstack-ignore: 理由」と書く。
# 旧名の DMMF_* の環境変数と「dmmf-ignore」も、そのまま使える。

set -u
# 旧名（dmmf-skills）の環境変数も読む
[ "${SSTACK_HOOK_DISABLED:-${DMMF_HOOK_DISABLED:-0}}" = "1" ] && exit 0

input="$(cat)"

# --- 編集されたファイルのパスを取り出す（jq → python3 → sed の順に試す） ---
file_path=""
if command -v jq >/dev/null 2>&1; then
  file_path="$(printf '%s' "$input" | jq -r '.tool_input.file_path // empty' 2>/dev/null)"
elif command -v python3 >/dev/null 2>&1; then
  file_path="$(printf '%s' "$input" | python3 -c 'import sys,json; print(json.load(sys.stdin).get("tool_input",{}).get("file_path",""))' 2>/dev/null)"
else
  file_path="$(printf '%s' "$input" | grep -o '"file_path"[[:space:]]*:[[:space:]]*"[^"]*"' | head -1 | sed -E 's/.*:[[:space:]]*"(.*)"/\1/; s/\\\\/\\/g')"
fi

case "$file_path" in
  *.d.ts) exit 0 ;;
  *.ts|*.tsx|*.mts|*.cts) ;;
  *) exit 0 ;;
esac
[ -f "$file_path" ] || exit 0

# 依存パッケージ、生成物、テストコードは対象外
if printf '%s' "$file_path" | grep -Eq '(node_modules|dist|build)[/\\]|[/\\](tests?|__tests__)[/\\]|\.(test|spec)\.[cm]?tsx?$'; then
  exit 0
fi

domain_pattern="${SSTACK_DOMAIN_PATH_PATTERN:-${DMMF_DOMAIN_PATH_PATTERN:-[/\\\\]domain[/\\\\]}}"
is_domain=0
printf '%s' "$file_path" | grep -Eq -- "$domain_pattern" && is_domain=1
base="$(basename "$file_path")"

findings=""
add() {
  # $1: ルール, $2: 説明, $3: grep -nE の正規表現, $4: 除外する正規表現（任意）
  local hits lines
  # コメント行と、「sstack-ignore」と書いた行は対象外
  hits="$(grep -nE -- "$3" "$file_path" 2>/dev/null | grep -Ev '^[0-9]+:[[:space:]]*(//|/\*|\*)' | grep -Ev '(sstack|dmmf)-ignore')"
  if [ -n "${4:-}" ] && [ -n "$hits" ]; then
    hits="$(printf '%s\n' "$hits" | grep -Ev -- "$4")"
  fi
  if [ -n "$hits" ]; then
    lines="$(printf '%s\n' "$hits" | cut -d: -f1 | head -10 | paste -sd, -)"
    findings="${findings}- ルール$1（${lines}行目）: $2
"
  fi
}

# すべての（テスト以外の）TypeScript ファイル
add 2 "switch に default があります。ユニオン型への switch ならケースを列挙してください。string や number への switch なら問題ありません" \
  '^[[:space:]]*default[[:space:]]*:'
add 2 "enum を使っています。文字列リテラルのユニオンか判別共用体にしてください" \
  '^[[:space:]]*(export[[:space:]]+)?(const[[:space:]]+)?enum[[:space:]]'

# ドメイン層だけ
if [ "$is_domain" = "1" ]; then
  if [ "$base" != "simple-types.ts" ]; then
    add 1 "ドメインで as によるキャストをしています。制約付きの型は simple-types.ts の create で作ってください（as const は問題ありません）" \
      '[^[:alnum:]_]as[[:space:]]+[A-Za-z_{[(]' '[^[:alnum:]_]as[[:space:]]+const\b'
  fi
  add 3 "ドメインで ! による non-null の断言をしている可能性があります。undefined の場合を型で扱ってください" \
    '[[:alnum:]_)]![.,;)]|[[:alnum:]_)]!\['
  add 7 "ドメインで現在時刻を直接取得しています。値か関数を引数で渡してください" \
    'Date\.now\(|new[[:space:]]+Date\('
  add 7 "ドメインで ID や乱数を直接生成しています。関数を引数で渡してください" \
    'Math\.random\(|crypto\.|randomUUID'
  add 7 "ドメインで I/O（コンソール・通信・環境変数・Node のモジュール）を使っています。依存は関数として引数で渡してください" \
    '\bconsole\.|(^|[^.[:alnum:]_])fetch\(|\bprocess\.|from[[:space:]]+["'"'"']node:|require\('
  add 8 "ドメインで zod を使っています。zod は infrastructure で DTO の形の確認に使い、業務ルールは制約付きの型で検証してください" \
    'from[[:space:]]+["'"'"']zod'
  add 6 "ドメインで例外を使っています。ドメインのエラーなら Result で返してください（回復不能なプログラミングエラーなら sstack-ignore で理由を書く）" \
    '\bthrow[[:space:]]|\btry[[:space:]]*\{|Promise\.reject'
  add 10 "ドメインで可変な値や書き換えを使っています。const、readonly、map / filter / reduce、スプレッド構文で新しい値を作ってください" \
    '^[[:space:]]*(let|var)[[:space:]]|\.(push|pop|shift|unshift|splice|sort|reverse|fill)\(|^[[:space:]]*(for|while)[[:space:]]*\('
  add 10 "ドメインにクラスや interface があります。type・判別共用体・関数で書いてください" \
    '^[[:space:]]*(export[[:space:]]+)?(default[[:space:]]+)?(abstract[[:space:]]+)?class[[:space:]]|^[[:space:]]*(export[[:space:]]+)?interface[[:space:]]'
  add 14 "ドメインから contracts・infrastructure・host を import しています。ドメインは自分の domain と src/lib だけに依存させてください" \
    'from[[:space:]]+["'"'"'][^"'"'"']*/(contracts|infrastructure|host)(/|["'"'"'])'
fi

# ルール14: contracts はどこにも依存しない
if printf '%s' "$file_path" | grep -Eq '[/\\]contracts[/\\]'; then
  add 14 "contracts から domain や infrastructure を import しています。contracts はどこにも依存させず、ドメイン型との変換は infrastructure に置いてください" \
    'from[[:space:]]+["'"'"'][^"'"'"']*/(domain|infrastructure|host)(/|["'"'"'])'
fi

# ルール13: common の肥大化（ドメイン層だけ）
if [ "$is_domain" = "1" ]; then
  if printf '%s' "$base" | grep -Eiq '^(utils?|helpers?|misc|extensions?|common)\.'; then
    findings="${findings}- ルール13: ファイル名「${base}」は何でも入る名前です。ドメインの概念の名前（addressing.ts、pricing.ts など）で分けてください
"
  fi
  if printf '%s' "$file_path" | grep -Eq '[/\\][Cc]ommon[/\\]'; then
    line_count="$(wc -l < "$file_path" | tr -d ' ')"
    if [ "${line_count:-0}" -gt "${SSTACK_COMMON_MAX_LINES:-${DMMF_COMMON_MAX_LINES:-300}}" ]; then
      findings="${findings}- ルール13: common のファイルが ${line_count} 行あります。概念ごとにファイルを分けることを検討してください（1つのワークフローでしか使っていないものは戻す）
"
    fi
  fi
fi

[ -z "$findings" ] && exit 0

reason="sstack 簡易チェックで違反の疑いが見つかりました（${file_path}）:
${findings}
sstack-typescript スキルのルールに照らして確認し、本当に違反なら直してください。誤検出なら無視してかまいません。"

if command -v jq >/dev/null 2>&1; then
  jq -n --arg r "$reason" '{decision: "block", reason: $r}'
elif command -v python3 >/dev/null 2>&1; then
  python3 -c 'import sys,json; print(json.dumps({"decision":"block","reason":sys.argv[1]}, ensure_ascii=False))' "$reason"
else
  # JSON を組み立てられない環境では、終了コード 2 と標準エラーでエージェントに伝える
  printf '%s\n' "$reason" >&2
  exit 2
fi
exit 0
