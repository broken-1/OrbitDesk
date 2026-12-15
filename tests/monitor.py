"""Run with python tests/monitor.py [path to OrbitDesk.exe] on Windows."""
from contextlib import closing
import json
import os
from pathlib import Path
import sqlite3
import subprocess
import sys
import tempfile

exe = Path(sys.argv[1] if len(sys.argv) > 1 else "src/OrbitDesk.exe").resolve(strict=True)
tid = "11111111-1111-1111-1111-111111111111"


def codex(path, records):
    path.mkdir()
    log = path / "log.jsonl"
    log.write_text("".join(json.dumps({"type": "response_item", "payload": item}) + "\n"
                           for item in records), encoding="utf8")
    with closing(sqlite3.connect(path / "state_5.sqlite", isolation_level=None)) as db:
        db.execute("CREATE TABLE threads(id,name,title,updated_at,rollout_path,archived,thread_source)")
        db.execute("INSERT INTO threads VALUES(?, 'Test','',strftime('%s','now'),?,0,'user')", (tid, str(log)))
    with closing(sqlite3.connect(path / "thread_history_1.sqlite", isolation_level=None)) as db:
        db.execute("CREATE TABLE thread_turns(thread_id,status,started_at,completed_at,rollout_ordinal)")
        db.execute("INSERT INTO thread_turns VALUES(?,'inProgress',strftime('%s','now'),0,1)", (tid,))


def gravity(path, steps, status="RUNNING"):
    (path / "conversations").mkdir(parents=True)
    with closing(sqlite3.connect(path / "summary.db", isolation_level=None)) as db:
        db.execute("""CREATE TABLE conversation_summaries(conversation_id,title,status,not_fully_idle,
                    killed,last_modified_time,last_user_input_time,nesting_depth)""")
        db.execute("INSERT INTO conversation_summaries VALUES(?,'Test',?,0,0,datetime(),datetime(),0)",
                   (tid, "CASCADE_RUN_STATUS_" + status))
    if steps is not None:
        with closing(sqlite3.connect(path / "conversations" / (tid + ".db"), isolation_level=None)) as db:
            db.execute("CREATE TABLE steps(idx INTEGER PRIMARY KEY, step_type, status)")
            db.executemany("INSERT INTO steps(step_type,status) VALUES(?,?)", steps)


def wrapped(code):
    return dict(type="custom_tool_call", name="exec", input=code, call_id="a")


with tempfile.TemporaryDirectory() as temp:
    root = Path(temp)
    prompt = wrapped("await tools.permissions__request_permissions({})")
    done = dict(type="custom_tool_call_output", call_id="a", output="done")
    ask = [dict(type="function_call", name="request_user_input_async", call_id="b"),
           dict(type="function_call_output", call_id="b", output='{"accepted":true}')]
    answer = json.dumps([dict(questionItemId=json.dumps(["request_user_input_async", "b", 0]))])
    reply = dict(type="message", role="user", content=[dict(text=(
        "<send_user_message_question_reply>" + answer + "</send_user_message_question_reply>"))])
    codex(root / "Wait-permission", [prompt])
    codex(root / "Busy-resolved", [prompt, done])
    codex(root / "Wait-async", ask + [prompt, done])
    codex(root / "Busy-answered", ask + [reply])
    codex(root / "Busy-literal", [wrapped('text("tools.request_permissions()") // ask_user()')])
    codex(root / "Wait-elevation", [wrapped('await tools.exec_command({sandbox_permissions:"require_escalated"})')])
    gravity(root / "Wait-step", [(14, 3), (132, 9), (132, 2)])
    gravity(root / "Busy-approved", [(14, 3), (132, 2)])
    gravity(root / "Busy-queued", [(132, 1), (132, 11)], "BUSY")
    gravity(root / "Busy-new-turn", [(132, 9), (14, 3), (132, 2)])
    gravity(root / "Busy-missing", None)
    gravity(root / "Sleep-idle", [(132, 9)], "IDLE")
    subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", r"""
        $ErrorActionPreference = 'Stop'
        $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($env:ORBIT_TEST_EXE))
        foreach ($case in Get-ChildItem -Directory) {
            $summary = Join-Path $case.FullName 'summary.db'
            if (Test-Path -LiteralPath $summary) {
                $snapshot = $asm.GetType('Orbit.Antigravity').GetMethod('Read').Invoke($null,@([string]$summary))
            } else {
                $reader = [Activator]::CreateInstance($asm.GetType('Orbit.Observer'), @($case.FullName))
                $snapshot = $reader.Read()
            }
            if ($snapshot.Jobs.Count -ne 1 -or $snapshot.Face.ToString() -ne $case.Name.Split('-')[0]) {
                throw ($case.Name + ' got ' + $snapshot.Face)
            }
            Write-Output ('PASS ' + $case.Name)
        }
    """], cwd=root, env=dict(os.environ, ORBIT_TEST_EXE=str(exe)), check=True)
