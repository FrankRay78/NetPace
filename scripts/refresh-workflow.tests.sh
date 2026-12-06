#!/usr/bin/env bash
#
# refresh-workflow.tests.sh — standalone check of the wiring that keeps the push credential out of
# the refresh agent's reach, and starts the refresh only where it should start.
#
# No tool reads a workflow file and says which job can read which secret, so this matrix does, from
# the working tree, for .github/workflows/refresh-prs.yml and refresh-pr.yml. It reads text, not
# what GitHub resolves, and stands in for neither the `refresh-push` environment's deployment branch
# policy, which lives in the repository's settings, nor a real refresh. Comment lines are ignored, so
# a header that names a secret is not a use of it. Each rule also runs against a copy of the files
# with the rule's own violation written in, so a rule that has stopped looking fails here, not
# silently. Exits non-zero on any failure.
#
#   Usage:  bash scripts/refresh-workflow.tests.sh

set -uo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO="$(cd "$HERE/.." && pwd)"

pass=0; fail=0; OUTPUT=
ok() { if eval "$2"; then echo "  ok   $1"; pass=$((pass+1)); else echo "  FAIL $1 -- output:[$OUTPUT]"; fail=$((fail+1)); fi; }

SB="$(mktemp -d)"
trap 'rm -rf "$SB"' EXIT

# code <file> — the file without its comment lines.
code() { grep -vE '^[[:space:]]*#' "$1"; }
# job <file> <name> — the lines of one job, without comment lines.
job() { code "$1" | awk -v header="  $2:" '$0 == header { on = 1; next } on && /^  [A-Za-z_-]+:/ { exit } on { print }'; }
# outside <file> <job> — every line of the file that is not in that job.
outside() { code "$1" | awk -v header="  $2:" '$0 == header { skip = 1; next } skip && /^  [A-Za-z_-]+:/ { skip = 0 } !skip { print }'; }

# Each rule takes a directory holding both workflows and succeeds when the wiring is right.
PRS=refresh-prs.yml; PR=refresh-pr.yml

# The blocks are captured first and searched with here-strings: `grep -q` in a pipeline can end the
# upstream command early, and under pipefail that reads as a failure that a negated rule mistakes
# for a pass.
rule_push_token_only_in_push_job() {
  local elsewhere pushed prs; elsewhere=$(outside "$1/$PR" push); pushed=$(job "$1/$PR" push); prs=$(code "$1/$PRS")
  ! grep -q 'REFRESH_PUSH_TOKEN' <<<"$elsewhere" && ! grep -q 'REFRESH_PUSH_TOKEN' <<<"$prs" \
    && grep -q 'secrets.REFRESH_PUSH_TOKEN' <<<"$pushed"
}
rule_claude_token_only_in_merge_job() {
  local elsewhere merged; elsewhere=$(outside "$1/$PR" merge); merged=$(job "$1/$PR" merge)
  ! grep -q 'secrets.CLAUDE_CODE_OAUTH_TOKEN' <<<"$elsewhere" && grep -q 'secrets.CLAUDE_CODE_OAUTH_TOKEN' <<<"$merged"
}
rule_environment_only_on_push_job() {
  local all pushed; all=$(code "$1/$PR"); pushed=$(job "$1/$PR" push)
  [ "$(grep -c 'environment:' <<<"$all")" = 1 ] && grep -qE '^    environment: refresh-push$' <<<"$pushed"
}
rule_push_job_runs_only_on_main() {
  local pushed; pushed=$(job "$1/$PR" push)
  grep -qE "^    if: .*github\.ref == 'refs/heads/main'" <<<"$pushed"
}
rule_merge_job_cannot_write() {
  local block others; block=$(job "$1/$PR" merge); others=$(grep -v 'secrets.CLAUDE_CODE_OAUTH_TOKEN' <<<"$block")
  grep -qE '^      contents: read$' <<<"$block" && ! grep -q 'write' <<<"$block" \
    && grep -q 'persist-credentials: false' <<<"$block" && ! grep -q 'environment:' <<<"$block" \
    && ! grep -qE 'secrets\.[A-Z_]+' <<<"$others"
}
rule_record_job_holds_no_credential() {
  local block; block=$(job "$1/$PR" record)
  grep -qE '^    permissions: \{\}$' <<<"$block" && ! grep -qE 'secrets\.|github\.token|persist-credentials' <<<"$block"
}
rule_push_job_runs_no_agent() {
  local block; block=$(job "$1/$PR" push | sed 's/gaffer-claude//g')
  ! grep -qiE 'claude|anthropic|npm |dotnet ' <<<"$block"
}
rule_agent_cannot_push_or_touch_protected_paths() {
  local block all; block=$(job "$1/$PR" merge); all=$(code "$1/$PR")
  ! grep -qE "git push|Bash\(gh " <<<"$block" \
    && grep -qF "'Edit(./.git/**)'" <<<"$block" && grep -qF "'Edit(./.github/workflows/**)'" <<<"$block" \
    && grep -qF "'Edit(./.claude/**)'" <<<"$block" && grep -qF -- '--setting-sources user' <<<"$block" \
    && grep -qF -- '--permission-mode default' <<<"$block" && grep -qE "^ +CLAUDE_CODE_SUBPROCESS_ENV_SCRUB: '1'$" <<<"$all"
}
rule_starts_only_on_a_push_to_main() {
  local prs pr; prs=$(code "$1/$PRS"); pr=$(code "$1/$PR")
  [ "$(awk '/^on:/ { on = 1; next } on && /^[a-z]/ { exit } on { print }' <<<"$prs" | tr -d ' \n')" = 'push:branches:[main]' ] \
    && [ "$(awk '/^on:/ { on = 1; next } on && /^[a-z]/ { exit } on && /^  [a-z_]+:/ { print $1 }' <<<"$pr" | tr -d '\n')" = 'workflow_call:' ]
}
rule_one_refresh_per_pull_request_at_a_time() {
  local block; block=$(job "$1/$PRS" refresh)
  grep -qF 'group: review-pr-${{ matrix.pr }}' <<<"$block" && grep -qE '^      cancel-in-progress: false$' <<<"$block" \
    && grep -qE '^      queue: max$' <<<"$block"
}
rule_secrets_are_named_not_inherited() {
  local prs named; prs=$(code "$1/$PRS"); named=$(grep -o 'secrets\.[A-Z_]*' <<<"$prs" | sort -u)
  ! grep -q 'secrets: inherit' <<<"$prs" && [ "$named" = "secrets.CLAUDE_CODE_OAUTH_TOKEN" ]
}

RULES=(
  "the push credential is named by the push job alone:push_token_only_in_push_job"
  "the Claude token is named by the merge job alone:claude_token_only_in_merge_job"
  "only the push job has an environment:environment_only_on_push_job"
  "the push job refuses any ref but main:push_job_runs_only_on_main"
  "the merge job has a token that cannot write and no credential in git:merge_job_cannot_write"
  "the record job holds no credential:record_job_holds_no_credential"
  "the push job runs no agent and no pull request code:push_job_runs_no_agent"
  "the agent may not push, and may not edit git, the workflows or .claude:agent_cannot_push_or_touch_protected_paths"
  "the refresh starts on a push to main and nothing else:starts_only_on_a_push_to_main"
  "each pull request is refreshed once at a time:one_refresh_per_pull_request_at_a_time"
  "the caller passes the one secret it needs, by name:secrets_are_named_not_inherited"
)

echo "The refresh workflows as committed:"
for entry in "${RULES[@]}"; do
  IFS=: read -r desc rule _ <<<"$entry"
  ok "$desc" "rule_$rule \"$REPO/.github/workflows\""
done

# Each rule is shown to fail when its own violation is written in: the violation is a line added to
# the file, in the job named, or a line taken out.
echo "The same rules against a violation of each:"
mutate() { # mutate <description> <rule> <file> <job> <line to add after the job's header, or empty> <pattern to delete, or empty>
  local d="$SB/$RANDOM$RANDOM"; mkdir -p "$d"
  cp "$REPO/.github/workflows/$PR" "$REPO/.github/workflows/$PRS" "$d/"
  if [ -n "$5" ]; then
    awk -v header="  $4:" -v add="$5" '{ print } $0 == header { print add }' "$d/$3" > "$d/x" && mv "$d/x" "$d/$3"
  fi
  if [ -n "$6" ]; then grep -vF -- "$6" "$d/$3" > "$d/x"; mv "$d/x" "$d/$3"; fi
  ok "$1" "! rule_$2 \"$d\""
}
mutate "the push credential read by the merge job"           push_token_only_in_push_job "$PR" merge '    env: { REFRESH_PUSH_TOKEN: "${{ secrets.REFRESH_PUSH_TOKEN }}" }' ''
mutate "the Claude token read by the push job"               claude_token_only_in_merge_job "$PR" push '    env: { CLAUDE_CODE_OAUTH_TOKEN: "${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}" }' ''
mutate "an environment on the merge job"                     environment_only_on_push_job "$PR" merge '    environment: refresh-push' ''
mutate "the push job without its refusal of another ref"     push_job_runs_only_on_main "$PR" push '' "github.ref == 'refs/heads/main'"
mutate "a write permission on the merge job"                 merge_job_cannot_write "$PR" merge '    permissions: { contents: write }' ''
mutate "a credential on the record job"                      record_job_holds_no_credential "$PR" record '    env: { T: "${{ github.token }}" }' ''
mutate "an agent in the push job"                            push_job_runs_no_agent "$PR" push '    env: { X: "claude" }' ''
mutate "the agent allowed to edit the workflows"             agent_cannot_push_or_touch_protected_paths "$PR" merge '' "'Edit(./.github/workflows/**)'"
mutate "the caller's push trigger without its branch limit"  starts_only_on_a_push_to_main "$PRS" select '' '    branches: [ main ]'
mutate "a refresh that is cancelled by the next one"         one_refresh_per_pull_request_at_a_time "$PRS" refresh '' '      queue: max'
mutate "a caller that passes every secret on"                secrets_are_named_not_inherited "$PRS" refresh '    secrets: inherit' ''

# The refresh's push has to start the required checks, which only the workflows that trigger on a
# pull request being pushed to do.
echo "The required checks start on a push to a pull request:"
for f in dotnet traceability link-check pr-issue-link shell-tests; do
  file="$REPO/.github/workflows/$f.yml"
  on=$(code "$file" | awk '/^on:/ { on = 1; next } on && /^[a-z]/ { exit } on { print }')
  OUTPUT=$on
  ok "$f.yml runs on a pull request into main, whatever files it changes" 'grep -qE "^  pull_request:" <<<"$on" && ! grep -qE "paths(-ignore)?:" <<<"$on"'
  types=$(grep -E '^    types:' <<<"$on" || true)
  ok "$f.yml does not narrow the pull request events to leave out a push" '[ -z "$types" ] || grep -q synchronize <<<"$types"'
done

echo ""
echo "RESULT: $pass passed, $fail failed"
[ "$fail" = 0 ]
