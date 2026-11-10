"""Q7: measures the latency of the polled exchange folder with MAME running
at normal speed. Starts MAME (through run.sh) with the spike plugin, sends
commands by writing command.json atomically, and times the reply
(status.json rewritten with the command id, and the new .nscap for captures).

Usage: python latency_test.py [game]
"""
import json
import os
import subprocess
import sys
import time
import uuid
from pathlib import Path

HERE = Path(__file__).resolve().parent
EXCHANGE = HERE / ".run" / "exchange_latency"


def send(command: str) -> str:
    cid = str(uuid.uuid4())
    tmp = EXCHANGE / "command.json.tmp"
    tmp.write_text(json.dumps({"id": cid, "command": command}), encoding="utf-8")
    os.replace(tmp, EXCHANGE / "command.json")
    return cid


def wait_status(cid: str, timeout: float = 10.0):
    start = time.perf_counter()
    status_path = EXCHANGE / "status.json"
    while time.perf_counter() - start < timeout:
        try:
            status = json.loads(status_path.read_text(encoding="utf-8"))
            if status.get("lastCommandId") == cid:
                return time.perf_counter() - start, status
        except (OSError, ValueError):
            pass  # absent, or being replaced
        time.sleep(0.005)
    return None, None


def main(game: str = "pbobblen") -> int:
    if EXCHANGE.exists():
        for p in sorted(EXCHANGE.rglob("*"), reverse=True):
            p.unlink() if p.is_file() else p.rmdir()
    EXCHANGE.mkdir(parents=True)
    env = dict(os.environ, NEOSPRITES_EXCHANGE_DIR=str(EXCHANGE).replace("\\", "/"))
    for k in ("NEOSPRITES_SPIKE_CAPTURE_AT", "NEOSPRITES_SPIKE_DUMP_AT", "NEOSPRITES_SPIKE_INJECT_AT", "NEOSPRITES_SPIKE_EXIT_AT"):
        env.pop(k, None)
    # normal speed: no -nothrottle (run.sh adds it, so call MAME through sh with an override)
    args = ["sh", str(HERE / "run.sh"), game, "60", "-video", "none", "-sound", "none", "-throttle",
            "-noplugin", "neosprites", "-plugin", "neosprites_spike"]
    mame = subprocess.Popen(args, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
    try:
        time.sleep(6)  # boot
        results = []
        for command in ["capture"] * 5 + ["pause", "capture", "capture", "resume", "capture"]:
            cid = send(command)
            latency, status = wait_status(cid)
            results.append((command, latency, status and status.get("paused"), status and status.get("frame"),
                            status and status.get("frameDone")))
            time.sleep(0.3)
        for command, latency, paused, frame, frame_done in results:
            shown = f"{latency * 1000:.0f} ms" if latency is not None else "TIMEOUT"
            print(f"{command:8s} reply after {shown:>8s}  paused={paused} frame={frame} frameDone={frame_done}")
        captures = sorted((EXCHANGE / "captures").glob("*.nscap"))
        print(f"captures written: {len(captures)}")
        send("exit")
        mame.wait(timeout=20)
    finally:
        if mame.poll() is None:
            mame.kill()
    return 0


if __name__ == "__main__":
    sys.exit(main(*sys.argv[1:]))
