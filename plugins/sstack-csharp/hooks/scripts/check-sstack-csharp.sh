#!/usr/bin/env bash
# sstack ルールの簡易チェック（PostToolUse フック）
# 編集された .cs ファイルを grep で調べ、違反の疑いがあればエージェントに伝える。
# 正確な判定ではないので、最終的な判断はエージェントとレビューに任せる。
#
# 設定（環境変数）:
#   SSTACK_DOMAIN_PATH_PATTERN  ドメイン層とみなすパスの正規表現（既定: [Dd]omain）
#   SSTACK_COMMON_MAX_LINES     Common のファイルの行数の目安（既定: 300）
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
  *.cs) ;;
  *) exit 0 ;;
esac
[ -f "$file_path" ] || exit 0

# テストコードは対象外
if printf '%s' "$file_path" | grep -Eq '([Tt]ests?)[/\\.]'; then
  exit 0
fi

domain_pattern="${SSTACK_DOMAIN_PATH_PATTERN:-${DMMF_DOMAIN_PATH_PATTERN:-[Dd]omain}}"
is_domain=0
printf '%s' "$file_path" | grep -Eq "$domain_pattern" && is_domain=1

findings=""
add() {
  # $1: ルール, $2: 説明, $3: grep -nE の正規表現, $4: 除外する正規表現（任意）
  local hits
  # コメント行と、行末に「sstack-ignore」と書いた行は対象外
  hits="$(grep -nE -- "$3" "$file_path" 2>/dev/null | grep -Ev '^[0-9]+:[[:space:]]*(//|/?\*)' | grep -Ev '(sstack|dmmf)-ignore')"
  if [ -n "${4:-}" ] && [ -n "$hits" ]; then
    hits="$(printf '%s\n' "$hits" | grep -Ev -- "$4")"
  fi
  if [ -n "$hits" ]; then
    lines="$(printf '%s\n' "$hits" | cut -d: -f1 | head -10 | paste -sd, -)"
    findings="${findings}- ルール$1（${lines}行目）: $2
"
  fi
}

# すべての（テスト以外の）C# ファイル
add 2 "switch に _ / default の腕があります。union（または closed 階層）に対する switch なら削除し、null => の腕で受けてください。string などへの switch なら問題ありません" \
  '^[[:space:]]*(_|default)[[:space:]]*(=>|:)'

# ドメイン層だけ
if [ "$is_domain" = "1" ]; then
  add 15 "ドメインからメッセージング（アウトボックスや配信）を使っています。ワークフローはイベントを返すだけにし、記録と配信は Infrastructure で行ってください" \
    '^[[:space:]]*using[[:space:]]+Messaging\b'
  add 7 "ドメインで現在時刻を直接取得しています。値か関数を引数で渡してください" \
    'DateTime(Offset)?\.(Now|UtcNow|Today)\b'
  add 7 "ドメインで ID や乱数を直接生成しています。関数を引数で渡してください" \
    'Guid\.NewGuid\(|new Random\(|Random\.Shared'
  add 7 "ドメインで I/O（コンソール・ファイル・HTTP・DB）を使っています。依存は delegate として引数で渡してください" \
    '\b(Console|File|Directory)\.|HttpClient|DbContext|ILogger'
  add 7 "ドメインで DI コンテナを使っています。DI は合成ルート（境界の層）だけで使い、ドメインには delegate 型で依存を渡してください" \
    'IServiceProvider|IServiceCollection|GetRequiredService|GetService<|\[FromServices\]|Microsoft\.Extensions\.DependencyInjection'
  add 6 "ドメインで例外を投げています。ドメインのエラーなら Result で返してください（プログラミングエラーなら UnreachableException）" \
    'throw new [A-Za-z.]*Exception' 'UnreachableException|NotImplementedException'
  add 10 "ドメイン型に setter があります。不変にしてください" \
    '\{[[:space:]]*get;[[:space:]]*(private[[:space:]]+)?set;'
  add 10 "ドメイン型が List<T> を公開しています。IReadOnlyList<T> などにしてください" \
    'public[[:space:]]+List<'
  add 1 "record struct は default で検証をすり抜けられます。制約付きの型なら sealed record（クラス）にしてください" \
    'record[[:space:]]+struct'
fi

# ルール14: Contracts はどこにも依存しない
if printf '%s' "$file_path" | grep -Eq '\.Contracts[/\\]'; then
  add 14 "Contracts から Domain や Infrastructure を参照しています。Contracts はどこにも依存させず、ドメイン型との変換は Infrastructure に置いてください" \
    '^[[:space:]]*using[[:space:]]+[A-Za-z0-9_.]*\.(Domain|Infrastructure)\b'
fi

# ルール13: Common の肥大化（ドメイン層だけ）
if [ "$is_domain" = "1" ]; then
  base="$(basename "$file_path")"
  if printf '%s' "$base" | grep -Eiq '^(utils?|helpers?|misc|extensions?|common)\.'; then
    findings="${findings}- ルール13: ファイル名「${base}」は何でも入る名前です。ドメインの概念の名前（Addressing、Pricing など）で分けてください
"
  fi
  if printf '%s' "$file_path" | grep -Eq '[/\\][Cc]ommon[/\\]'; then
    line_count="$(wc -l < "$file_path" | tr -d ' ')"
    if [ "${line_count:-0}" -gt "${SSTACK_COMMON_MAX_LINES:-${DMMF_COMMON_MAX_LINES:-300}}" ]; then
      findings="${findings}- ルール13: Common のファイルが ${line_count} 行あります。概念ごとにファイルを分けることを検討してください（1つのワークフローでしか使っていないものは戻す）
"
    fi
  fi
fi

[ -z "$findings" ] && exit 0

reason="sstack 簡易チェックで違反の疑いが見つかりました（${file_path}）:
${findings}
sstack-csharp スキルのルールに照らして確認し、本当に違反なら直してください。誤検出なら無視してかまいません。"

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
