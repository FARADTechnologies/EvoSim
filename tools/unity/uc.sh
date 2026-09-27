#!/usr/bin/env bash
# uc <command> [args...]  - run a Unity CLI editor command, retrying while the editor is busy
# ueval '<C# code>'        - run eval and print only the result
# utask <name>             - wait for a deferred EvoSim task and print its outcome
# urefresh                 - import files written outside the editor and recompile
# Usage: source tools/unity/uc.sh   (Git Bash on Windows; set UNITY_CLI to override the CLI path)
export UNITY_NO_CONSENT_PROMPT=1
U="${UNITY_CLI:-$(cygpath -u "$LOCALAPPDATA")/Unity/bin/unity.exe}"
P="$(cygpath -m "$(cd "$(dirname "${BASH_SOURCE[0]}")/../../unity" && pwd)")"

uc() {
  local out
  for attempt in $(seq 1 40); do
    out=$("$U" --no-banner --json command "$@" --project-path "$P" --timeout 120 2>&1)
    if echo "$out" | grep -qE "503|Server Busy|Cannot connect|Connection r|Network error|No Pipeline instance"; then
      python -c "import time; time.sleep(6)"; continue
    fi
    break
  done
  echo "$out" | python -c "
import sys, json
raw = sys.stdin.read()
try:
    d = json.loads(raw)
except Exception:
    print(raw[-600:]); sys.exit()
if d.get('success'):
    r = (d.get('data') or {}).get('result')
    print(json.dumps(r, ensure_ascii=False)[:1500] if not isinstance(r, str) else r[:1500])
else:
    print('ERROR', json.dumps(d.get('errors'), ensure_ascii=False)[:1500])
"
}

ueval() { uc eval --code "$1"; }

utask() {
  local out
  for attempt in $(seq 1 120); do
    out=$(uc evosim_task_status --name "$1")
    echo "$out" | grep -qE '"state": "(completed|failed|unknown)"' && break
    python -c "import time; time.sleep(5)"
  done
  echo "$out"
}

# urefresh - import files written outside the editor, then wait for the compile/reload to finish
urefresh() {
  uc eval --code 'UnityEditor.AssetDatabase.Refresh(); return "refreshed";' >/dev/null
  uc eval --code 'UnityEditor.AssetDatabase.Refresh(); return "refreshed";'
  for attempt in $(seq 1 60); do
    s=$(uc editor_status)
    echo "$s" | grep -q '"compiling": false' && echo "$s" | grep -q '"domainReloadInProgress": false' && break
    python -c "import time; time.sleep(5)"
  done
  "$U" --no-banner --json recompile --project-path "$P" --timeout 600 2>&1 | python -c "import sys,json; d=json.load(sys.stdin); x=d.get('data') or {}; print('recompile:', x.get('status'), x.get('errors'), d.get('errors'))"
}
