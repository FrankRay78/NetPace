#!/usr/bin/env bash
#
# refresh-workflow.tests.sh — standalone check of the wiring that keeps the push credential out of
# the refresh agent's reach, and starts the refresh only where it should start.
#
# This matrix reads the working tree. Its wiring rules read .github/workflows/refresh-prs.yml and
# refresh-pr.yml as text, not as GitHub resolves them, and stand in for neither the `refresh-push`
# environment's deployment branch policy, which lives in the repository's settings, nor a real
# refresh. Comment lines are ignored, so a header that names a secret is not a use of it. Each wiring
# rule also runs against a copy of the files with the rule's own violation written in, so a rule that
# has stopped looking fails here, not silently. It then runs some of refresh-pr.yml's own `run:`
# blocks, and checks that the required checks' workflows start on a push to a pull request. Exits
# non-zero on any failure.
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
# triggers <file> — the lines under the file's `on:`, without comment lines.
triggers() { code "$1" | awk '/^on:/ { on = 1; next } on && /^[a-z]/ { exit } on { print }'; }

# Each rule takes a directory holding both workflows and succeeds when the wiring is right.
PRS=refresh-prs.yml; PR=refresh-pr.yml

# The blocks are captured first and searched with here-strings: `grep -q` in a pipeline can end the
# upstream command early, and under pipefail that reads as a failure that a negated rule mistakes
# for a pass.
# An environment secret reaches a called workflow's job only when the caller passes it by name, so
# the declaration and the pass-through are required, and are the only mentions outside the push job.
DECLARED='      REFRESH_PUSH_TOKEN:'
PASSED='      REFRESH_PUSH_TOKEN: ${{ secrets.REFRESH_PUSH_TOKEN }}'
rule_push_token_only_in_push_job() {
  local elsewhere pushed called prs rest
  elsewhere=$(outside "$1/$PR" push); pushed=$(job "$1/$PR" push); called=$(code "$1/$PR"); prs=$(code "$1/$PRS")
  rest=$(grep -vxF -- "$DECLARED" <<<"$elsewhere"; grep -vxF -- "$PASSED" <<<"$prs")
  ! grep -q 'REFRESH_PUSH_TOKEN' <<<"$rest" \
    && grep -qxF -- "$DECLARED" <<<"$called" && grep -qxF -- "$PASSED" <<<"$prs" \
    && grep -qE '^ +token: \$\{\{ secrets\.REFRESH_PUSH_TOKEN \}\}$' <<<"$pushed"
}
# A read-only mode would not do: the suite runs as the runner user, which could lift it.
rule_agent_cannot_rewrite_gaffer() {
  local block; block=$(job "$1/$PR" merge)
  grep -qE '^ +dir=/gaffer$' <<<"$block" && grep -qE '^ +sudo git clone .* "\$dir"$' <<<"$block" \
    && ! grep -qF '$RUNNER_TEMP/gaffer' <<<"$block"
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
  grep -qE '^      contents: read$' <<<"$block" && ! grep -qE ':[[:space:]]*write\b|write-all' <<<"$block" \
    && grep -q 'persist-credentials: false' <<<"$block" && ! grep -q 'environment:' <<<"$block" \
    && ! grep -qE 'secrets\.[A-Z_]+' <<<"$others"
}
rule_record_job_holds_no_credential() {
  local block; block=$(job "$1/$PR" record)
  grep -qE '^    permissions: \{\}$' <<<"$block" && ! grep -qE 'secrets\.|github\.token|persist-credentials' <<<"$block"
}
rule_push_job_runs_no_agent() {
  local block; block=$(job "$1/$PR" push | sed 's/gaffer-claude//g')
  ! grep -qiE 'claude|anthropic|npm |dotnet ' <<<"$block" && ! grep -qE '^ +ref:' <<<"$block"
}
# The whole of what the agent is granted: a rule that only looked for the denials would pass a
# widened allow list.
GRANTED=$(cat <<'GRANTED'
allowed=(Read Glob Grep 'Edit(./**)'
'Bash(git status:*)' 'Bash(git diff:*)' 'Bash(git log:*)' 'Bash(git show:*)'
'Bash(git rev-parse:*)' 'Bash(git rev-list:*)' 'Bash(git merge-base:*)' 'Bash(git ls-files:*)'
'Bash(git add:*)' 'Bash(git commit:*)'
'Bash(dotnet build ./src:*)' 'Bash(dotnet test ./src:*)')
denied=('Bash(git *--output*)' 'Read(//proc/**)'
'Edit(./.git/**)' 'Edit(./.github/workflows/**)' 'Edit(./.claude/**)')
bash "$GAFFER/chain/refresh-pr.sh" merge "$PR_NUMBER" --out "$RUNNER_TEMP/refresh" \
--before-agent "$RUNNER_TEMP/before-agent.sh" -- \
--add-dir "$GAFFER" --permission-mode default --setting-sources user \
--allowedTools "$(IFS=,; echo "${allowed[*]}")" --disallowedTools "$(IFS=,; echo "${denied[*]}")"
GRANTED
)
rule_agent_cannot_push_or_touch_protected_paths() {
  local block all granted; block=$(job "$1/$PR" merge); all=$(code "$1/$PR")
  granted=$(awk '/^ +(allowed|denied)=\(/ { list = 1 } list { print } list && /\)$/ { list = 0 }
    /refresh-pr\.sh" merge/ { call = 1 } call { print } call && !/\\$/ { call = 0 }' <<<"$block" | sed 's/^ *//')
  [ "$granted" = "$GRANTED" ] && ! grep -qE "git push|Bash\(gh " <<<"$block" \
    && grep -qE "^ +CLAUDE_CODE_SUBPROCESS_ENV_SCRUB: '1'$" <<<"$all"
}
rule_guard_gates_the_push() {
  local pushed guard gate push; pushed=$(job "$1/$PR" push)
  guard=$(grep -nF 'bash scripts/refresh-guard.sh' <<<"$pushed" | cut -d: -f1)
  gate=$(grep -nF "if: steps.guard.outputs.refused == 'false'" <<<"$pushed" | cut -d: -f1)
  push=$(grep -nF 'refresh-pr.sh" push' <<<"$pushed" | cut -d: -f1)
  [ -n "$guard" ] && [ -n "$gate" ] && [ -n "$push" ] && [ "$guard" -lt "$gate" ] && [ "$gate" -lt "$push" ]
}
rule_starts_only_on_a_push_to_main() {
  [ "$(triggers "$1/$PRS" | tr -d ' \n')" = 'push:branches:[main]' ] \
    && [ "$(triggers "$1/$PR" | awk '/^  [a-z_]+:/ { print $1 }' | tr -d '\n')" = 'workflow_call:' ]
}
rule_one_refresh_per_pull_request_at_a_time() {
  local block; block=$(job "$1/$PRS" refresh)
  grep -qF 'group: review-pr-${{ matrix.pr }}' <<<"$block" && grep -qE '^      cancel-in-progress: false$' <<<"$block" \
    && grep -qE '^      queue: max$' <<<"$block"
}
rule_secrets_are_named_not_inherited() {
  local prs named; prs=$(code "$1/$PRS"); named=$(grep -o 'secrets\.[A-Z_]*' <<<"$prs" | sort -u)
  ! grep -q 'secrets: inherit' <<<"$prs" && [ "$named" = "secrets.CLAUDE_CODE_OAUTH_TOKEN
secrets.GAFFER_STATS_APP_ID
secrets.GAFFER_STATS_APP_KEY
secrets.REFRESH_PUSH_TOKEN" ]
}
# The stats repository's credentials are declared, and otherwise named by the ship job alone.
rule_stats_credentials_only_in_ship_job() {
  local elsewhere shipped
  elsewhere=$(outside "$1/$PR" ship | grep -vxE '      GAFFER_STATS_APP_(ID|KEY):'); shipped=$(job "$1/$PR" ship)
  ! grep -q 'GAFFER_STATS_' <<<"$elsewhere" \
    && grep -qF 'secrets.GAFFER_STATS_APP_ID' <<<"$shipped" && grep -qF 'secrets.GAFFER_STATS_APP_KEY' <<<"$shipped"
}

RULES=(
  "the push credential is passed by name and read by the push job alone:push_token_only_in_push_job"
  "the pull request's code cannot rewrite the agent's gaffer clone:agent_cannot_rewrite_gaffer"
  "the Claude token is named by the merge job alone:claude_token_only_in_merge_job"
  "only the push job has an environment:environment_only_on_push_job"
  "the push job refuses any ref but main:push_job_runs_only_on_main"
  "the merge job has a token that cannot write and no credential in git:merge_job_cannot_write"
  "the record job holds no credential:record_job_holds_no_credential"
  "the push job runs no agent and no pull request code:push_job_runs_no_agent"
  "nothing is pushed unless the guard let it through:guard_gates_the_push"
  "the agent may not push, and may not edit git, the workflows or .claude:agent_cannot_push_or_touch_protected_paths"
  "the refresh starts on a push to main and nothing else:starts_only_on_a_push_to_main"
  "each pull request is refreshed once at a time:one_refresh_per_pull_request_at_a_time"
  "the caller passes the secrets it needs, by name:secrets_are_named_not_inherited"
  "the stats repository's credentials are named by the ship job alone:stats_credentials_only_in_ship_job"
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
mutate "a caller that does not pass the push credential on"  push_token_only_in_push_job "$PRS" refresh '' "$PASSED"
mutate "a gaffer clone the runner user owns"                 agent_cannot_rewrite_gaffer "$PR" merge '' 'sudo git clone'
mutate "the Claude token read by the push job"              claude_token_only_in_merge_job "$PR" push '    env: { CLAUDE_CODE_OAUTH_TOKEN: "${{ secrets.CLAUDE_CODE_OAUTH_TOKEN }}" }' ''
mutate "an environment on the merge job"                     environment_only_on_push_job "$PR" merge '    environment: refresh-push' ''
mutate "the push job without its refusal of another ref"     push_job_runs_only_on_main "$PR" push '' "github.ref == 'refs/heads/main'"
mutate "a write permission on the merge job"                 merge_job_cannot_write "$PR" merge '    permissions: { contents: write }' ''
mutate "a credential on the record job"                      record_job_holds_no_credential "$PR" record '    env: { T: "${{ github.token }}" }' ''
mutate "an agent in the push job"                            push_job_runs_no_agent "$PR" push '    env: { X: "claude" }' ''
mutate "the agent allowed to edit the workflows"             agent_cannot_push_or_touch_protected_paths "$PR" merge '' "'Edit(./.github/workflows/**)'"
mutate "a changed allow list"                                agent_cannot_push_or_touch_protected_paths "$PR" merge '' "'Bash(git add:*)'"
mutate "the push job checking out the pull request"          push_job_runs_no_agent "$PR" push '          ref: refs/pull/1/head' ''
mutate "a push that does not wait on the guard"              guard_gates_the_push "$PR" push '' "steps.guard.outputs.refused == 'false'"
mutate "the caller's push trigger without its branch limit"  starts_only_on_a_push_to_main "$PRS" select '' '    branches: [ main ]'
mutate "a refresh that is cancelled by the next one"         one_refresh_per_pull_request_at_a_time "$PRS" refresh '' '      queue: max'
mutate "a caller that passes every secret on"                secrets_are_named_not_inherited "$PRS" refresh '    secrets: inherit' ''
mutate "the stats credentials read by the merge job"         stats_credentials_only_in_ship_job "$PR" merge '    env: { K: "${{ secrets.GAFFER_STATS_APP_KEY }}" }' ''

# script <step name> — that step's `run: |` block of refresh-pr.yml, unindented.
script() {
  awk -v name="- name: $1" '
    { line = $0; sub(/^ +/, "", line) }
    line == name { step = 1; next }
    step && line == "run: |" { run = 1; step = 0; match($0, /^ */); base = RLENGTH; next }
    run { match($0, /^ */); if (NF && RLENGTH <= base) exit; print substr($0, base + 3) }
  ' "$REPO/.github/workflows/$PR"
}

mkdir -p "$SB/bin"
cat > "$SB/bin/gh" <<'STUB'
#!/usr/bin/env bash
case "$1 $2" in
  "pr view") printf '%s' "$PR_JSON" ;;
  "pr comment") while [ "$1" != --body-file ]; do shift; done; cp "$2" "$STUB_DIR/comment.md" ;;
  "pr list") printf '%s' "$PR_LIST" ;;
  "api repos/"*) echo 1 ;;
  "api --paginate")
    while [ "$1" != --jq ]; do shift; done
    jq -n --rawfile body "$STUB_DIR/comment.md" \
      '[{user: {login: "github-actions[bot]"}, body: $body, created_at: "2027-01-01T00:00:00Z"}]' | jq -r "$2" ;;
  *) echo "stub gh: unexpected call: $*" >&2; exit 1 ;;
esac
STUB
printf '#!/usr/bin/env bash\nexit 0\n' > "$SB/bin/git"
chmod +x "$SB/bin/gh" "$SB/bin/git"
export STUB_DIR="$SB/stub"; mkdir -p "$STUB_DIR"

echo "The merge job reads the pull request again before refreshing it:"
head=$(printf '%040x' 7)
# resolve <jq edit> — run the step against an eligible pull request changed by the edit. The
# selection's listing keeps the unedited one, as a selection made before the change would.
resolve() {
  local pr eligible
  eligible=$(jq -cn --arg head "$head" '{number: 7, state: "OPEN", isDraft: false, isCrossRepository: false,
    baseRefName: "main", headRefOid: $head, author: {login: "FrankRay78"}}')
  pr=$(jq -c "$1" <<<"$eligible")
  : > "$STUB_DIR/output"
  OUTPUT=$(cd "$REPO" && PR_JSON=$pr PR_LIST="[$eligible]" PR_NUMBER=7 GITHUB_REPOSITORY=example/repo \
    GITHUB_OUTPUT="$STUB_DIR/output" PATH="$SB/bin:$PATH" bash -c "$(script 'Resolve the PR head')" 2>&1
    cat "$STUB_DIR/output")
}
: > "$STUB_DIR/comment.md"
resolve .
ok "an eligible one is refreshed from the head just read" 'grep -qx "run=true" <<<"$OUTPUT" && grep -qx "head=$head" <<<"$OUTPUT"'
printf '<!-- gaffer-refresh-failed head=%s -->\n' "$head" > "$STUB_DIR/comment.md"
resolve .
ok "one given up on while this refresh waited is left alone" 'grep -qx "run=false" <<<"$OUTPUT" && ! grep -q "run=true" <<<"$OUTPUT"'
: > "$STUB_DIR/comment.md"
for edit in '.state = "MERGED"' '.isDraft = true' '.isCrossRepository = true' '.baseRefName = "release"' '.author.login = "someone"'; do
  resolve "$edit"
  ok "one with $edit is left alone" 'grep -qx "run=false" <<<"$OUTPUT" && ! grep -q "run=true" <<<"$OUTPUT"'
done

echo "Main's rules are put in place before the agent starts:"
RUNNER_TEMP="$SB/runner"; mkdir -p "$RUNNER_TEMP"
RUNNER_TEMP="$RUNNER_TEMP" bash -c "$(script "Write the script that puts main's rules in place")"
R="$SB/rules"
r() { GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_SYSTEM=/dev/null git -C "$R" -c user.name=t -c user.email=t@example.test "$@"; }
git init -q -b main "$R"
mkdir -p "$R/.claude/memory"; echo base > "$R/.claude/memory/MEMORY.md"
echo base > "$R/CLAUDE.md"; echo base > "$R/CONVENTIONS.md"; r add -A; r commit -q -m base
r checkout -q -b feature
r rm -q .claude/memory/MEMORY.md
echo theirs > "$R/CLAUDE.md"; echo theirs > "$R/CONVENTIONS.md"; echo theirs > "$R/REVIEW.md"
r add -A; r commit -q -m feature
r checkout -q main
echo main > "$R/CONVENTIONS.md"; r add -A; r commit -q -m main
r update-ref refs/remotes/origin/main main
r checkout -q feature
r merge -q --no-edit main >/dev/null 2>&1
staged=$(r ls-files --stage)
OUTPUT=$(cd "$R" && bash "$RUNNER_TEMP/before-agent.sh" 2>&1)
ok "the pull request's copy gives way to main's" '[ "$(cat "$R/CLAUDE.md")" = base ]'
ok "a conflicted file is left as the merge left it" 'grep -q "^<<<<<<<" "$R/CONVENTIONS.md" && grep -qx theirs "$R/CONVENTIONS.md"'
ok "one main does not have is removed" '[ ! -e "$R/REVIEW.md" ]'
ok "the memory index is main's, even where the pull request deleted its folder" '[ "$(cat "$R/.claude/memory/MEMORY.md")" = base ]'
ok "nothing is staged" '[ "$(r ls-files --stage)" = "$staged" ]'

echo "A refused resolution is not refreshed again until its head changes:"
G="$SB/guard"; mkdir -p "$G/scripts" "$G/temp/refresh"
head=$(printf '%040x' 7)
printf '{"head":"%s"}' "$head" > "$G/temp/refresh/refresh.json"
printf 'echo .github/workflows/ci.yml\nexit 1\n' > "$G/scripts/refresh-guard.sh"
guard_step() {
  : > "$STUB_DIR/output"; rm -f "$STUB_DIR/comment.md"
  (cd "$G" && PR_NUMBER=7 GITHUB_REPOSITORY=example/repo GITHUB_OUTPUT="$STUB_DIR/output" RUNNER_TEMP="$G/temp" \
    PATH="$SB/bin:$PATH" bash -c "$(script 'Refuse a resolution that changes a workflow file')" >/dev/null 2>&1)
}
guard_step; rc=$?
OUTPUT=$(cat "$STUB_DIR/output" "$STUB_DIR/comment.md" 2>&1)
ok "it is refused with a comment naming the file" '[ "$rc" = 0 ] && grep -qx "refused=true" <<<"$OUTPUT" && grep -qx ".github/workflows/ci.yml" <<<"$OUTPUT"'
list=$(jq -cn --arg head "$head" '[{number: 7, headRefOid: $head, baseRefName: "main", isDraft: false, isCrossRepository: false, author: {login: "FrankRay78"}}]')
OUTPUT=$(PR_LIST=$list GH_REPO=example/repo PATH="$SB/bin:$PATH" bash "$HERE/refresh-select.sh" 2>&1)
ok "the selection reads that comment and leaves the pull request out" '[ "$OUTPUT" = "[]" ]'
printf 'exit 0\n' > "$G/scripts/refresh-guard.sh"
guard_step; rc=$?
OUTPUT=$(cat "$STUB_DIR/output")
ok "a resolution the guard accepts is let through with no comment" '[ "$rc" = 0 ] && [ "$OUTPUT" = "refused=false" ] && [ ! -e "$STUB_DIR/comment.md" ]'
printf 'exit 2\n' > "$G/scripts/refresh-guard.sh"
PR_JSON=$(jq -cn --arg head "$head" '{state: "OPEN", headRefOid: $head}') guard_step; rc=$?
OUTPUT=$(cat "$STUB_DIR/output")
ok "a guard that cannot decide fails the step and lets nothing through" '[ "$rc" != 0 ] && ! grep -q refused <<<"$OUTPUT"'
for now in '{state: "OPEN", headRefOid: "moved"}' '{state: "MERGED", headRefOid: $head}'; do
  PR_JSON=$(jq -cn --arg head "$head" "$now") guard_step; rc=$?
  OUTPUT=$(cat "$STUB_DIR/output")
  ok "one that cannot decide about $now ends quietly and lets nothing through" '[ "$rc" = 0 ] && ! grep -q refused <<<"$OUTPUT"'
done

# The refresh's push has to start the required checks, which only the workflows that trigger on a
# pull request being pushed to do.
echo "The required checks start on a push to a pull request:"
for f in dotnet traceability link-check pr-issue-link shell-tests; do
  file="$REPO/.github/workflows/$f.yml"
  on=$(triggers "$file")
  OUTPUT=$on
  ok "$f.yml runs on a pull request into main, whatever files it changes" 'grep -qE "^  pull_request:" <<<"$on" && ! grep -qE "paths(-ignore)?:" <<<"$on"'
  types=$(grep -E '^    types:' <<<"$on" || true)
  ok "$f.yml does not narrow the pull request events to leave out a push" '[ -z "$types" ] || grep -q synchronize <<<"$types"'
done

echo ""
echo "RESULT: $pass passed, $fail failed"
# Declared exactly, never as a floor: a deleted block or an emptied loop list lowers the count with
# no failure to show for it (CONVENTIONS.md, Testing). Change it together with the cases.
declared=59
[ "$((pass + fail))" -eq "$declared" ] || { echo "FAIL: declared $declared cases, ran $((pass + fail))" >&2; exit 1; }
[ "$fail" = 0 ]
