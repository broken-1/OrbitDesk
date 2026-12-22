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
    gravity(root / "Error-ag-message", [(14, 3), (15, 7), (17, 3)], "IDLE")
    gravity(root / "Error-ag-step", [(14, 3), (15, 7)], "IDLE")
    gravity(root / "Sleep-ag-recovered", [(14, 3), (132, 7), (15, 3)], "IDLE")
    gravity(root / "Sleep-ag-canceled", [(14, 3), (15, 6)], "IDLE")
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
            if ($case.Name -eq 'Wait-async' -and -not $snapshot.Jobs[0].Asking) {
                throw 'Wait-async should set Asking=true'
            }
            if ($case.Name -eq 'Wait-permission' -and $snapshot.Jobs[0].Asking) {
                throw 'Wait-permission should set Asking=false'
            }
            Write-Output ('PASS ' + $case.Name)
        }
        $parser = New-Object System.Web.Script.Serialization.JavaScriptSerializer
        $agJson = '{"groups":[{"displayName":"Gemini Models","buckets":[{"window":"weekly","remainingFraction":0.96},{"window":"5h","remainingFraction":0.90}]},{"displayName":"Claude Models","buckets":[{"window":"daily","remainingFraction":0.50},{"window":"five_hour","remainingFraction":0.80},{"window":"hourly","remainingFraction":0.70}]}]}'
        $agMap = $parser.DeserializeObject($agJson)
        $quota = $asm.GetType('Orbit.Antigravity').GetMethod('ParseQuota').Invoke($null, @($agMap))
        $labels = @($quota.Windows | ForEach-Object { $_.Group + ':' + $_.Label + ':' + $_.Minutes }) -join ','
        if ($labels -ne 'Gemini:5h:300,Gemini:7d:10080,Claude:1h:60,Claude:5h:300,Claude:1d:1440') {
            throw ('Quota order mismatch: ' + $labels)
        }
        Write-Output ('PASS Quota-order (' + $labels + ')')
        Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
        $disp = [Activator]::CreateInstance($asm.GetType('Orbit.Display'))
        $disp.Mode = [Enum]::Parse($asm.GetType('Orbit.AgentMode'), 'Both')
        $disp.Page = 1
        $disp.Gravity.Amount = $quota
        if ($disp.AgQuotaGroup -ne 0) { throw 'Expected initial group 0' }
        if ($disp.ToggleQuotaAt((New-Object System.Windows.Point 150, 100))) { throw 'Codex card should not toggle AG' }
        if (-not $disp.OnQuotaCard((New-Object System.Windows.Point 150, 100))) { throw 'Codex card hit should stay on quota page' }
        if ($disp.OnQuotaCard((New-Object System.Windows.Point 150, 42))) { throw 'Header click should not be treated as quota card' }
        if (-not $disp.ToggleQuotaAt((New-Object System.Windows.Point 150, 190)) -or $disp.AgQuotaGroup -ne 1) { throw 'First AG click should switch to group 1' }
        if (-not $disp.ToggleQuotaAt((New-Object System.Windows.Point 150, 190)) -or $disp.AgQuotaGroup -ne 0) { throw 'Second AG click should wrap to group 0' }
        Write-Output 'PASS Quota-click-toggle'
        $appInfo = $asm.GetType('Orbit.AppInfo')
        $ver = [string]$appInfo.GetField('Version').GetValue($null)
        $tag = [string]$appInfo.GetField('Tag').GetValue($null)
        $fvi = [Diagnostics.FileVersionInfo]::GetVersionInfo($env:ORBIT_TEST_EXE)
        if ($tag -ne ('v' + $ver) -or $fvi.ProductVersion -ne $ver -or $fvi.FileVersion -ne ($ver + '.0')) {
            throw ('Version mismatch: tag=' + $tag + ' product=' + $fvi.ProductVersion + ' file=' + $fvi.FileVersion)
        }
        Write-Output ('PASS Version-metadata (' + $tag + ')')
    """], cwd=root, env=dict(os.environ, ORBIT_TEST_EXE=str(exe)), check=True)
