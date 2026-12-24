"""Run a disposable HTTP/OTLP smoke test without Grafana credentials."""

import gzip
import os
import subprocess
import sys
import threading
from collections import defaultdict
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
received = defaultdict(list)
lock = threading.Lock()


class Collector(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def do_POST(self):
        if self.headers.get("Transfer-Encoding", "").lower() == "chunked":
            chunks = []
            while True:
                size = int(self.rfile.readline().split(b";", 1)[0], 16)
                if size == 0:
                    while self.rfile.readline().strip():
                        pass
                    break
                chunks.append(self.rfile.read(size))
                self.rfile.read(2)
            payload = b"".join(chunks)
        else:
            payload = self.rfile.read(int(self.headers.get("Content-Length", "0")))
        if self.headers.get("Content-Encoding") == "gzip":
            payload = gzip.decompress(payload)
        with lock:
            received[self.path].append((payload, "Authorization" in self.headers))
        self.send_response(200)
        self.send_header("Content-Type", "application/x-protobuf")
        self.send_header("Content-Length", "0")
        self.send_header("Connection", "close")
        self.end_headers()
        self.close_connection = True

    def log_message(self, *_args):
        pass


def main():
    collector = ThreadingHTTPServer(("127.0.0.1", 0), Collector)
    thread = threading.Thread(target=collector.serve_forever, daemon=True)
    thread.start()
    environment = os.environ.copy()
    environment.update({
        "Observability__Enabled": "true",
        "Observability__Endpoint": f"http://127.0.0.1:{collector.server_port}/otlp",
        "Observability__InstanceId": "",
        "Observability__Credential": "",
        "Observability__TraceSampleRatio": "1",
        "OTEL_EXPORTER_OTLP_HEADERS": "Authorization=Basic example-fixture",
    })
    try:
        run = subprocess.run(
            ["dotnet", "run", "--project", "DummyClient/DummyClient.csproj", "-c", "Release",
             "--no-build", "--no-restore", "--", "--clients", "1", "--concurrency", "1",
             "--output", "DummyClient/temp-build/ObservabilitySmokeResult.md"],
            cwd=ROOT, env=environment, capture_output=True, text=True,
            encoding="utf-8", errors="replace", timeout=240, check=False,
        )
        print(run.stdout)
        if run.returncode:
            raise AssertionError(f"DummyClient exited {run.returncode}: {run.stderr[-2000:]}")
        with lock:
            snapshot = {path: list(items) for path, items in received.items()}
        for signal, marker in {
            "traces": b"api/player/stats/me",
            "metrics": b"http.server.request.duration",
            "logs": b"Application event",
        }.items():
            items = snapshot.get(f"/otlp/v1/{signal}", [])
            assert items, f"No OTLP {signal} received"
            assert marker in b"".join(body for body, _ in items), f"Missing {signal} marker"
            print(f"PASS: OTLP {signal} ({len(items)} HTTP requests)")
        metric_payload = b"".join(body for body, _ in snapshot["/otlp/v1/metrics"])
        for marker in (b"dotnet.process.memory.working_set", b"dotnet.process.cpu.time",
                       b"db.client.connections.usage"):
            assert marker in metric_payload, f"Missing runtime/DB metric: {marker!r}"
        trace_payload = b"".join(body for body, _ in snapshot["/otlp/v1/traces"])
        assert b"MySQL Execute" in trace_payload, "Missing database execution span"
        print("PASS: process CPU/memory, MySQL pool metrics and database execution spans")
        for items in snapshot.values():
            for payload, authenticated in items:
                assert not authenticated, "Inherited OTLP authorization reached local receiver"
                for forbidden in (
                    b"db.statement", b"db.query.text", b"db.connection_string", b"url.full",
                    b"exception.message", b"exception.stacktrace", b"@example.invalid",
                ):
                    assert forbidden not in payload, f"Sensitive telemetry field: {forbidden!r}"
        print("PASS: no raw SQL, URLs, email, exception messages or inherited authorization")
    finally:
        collector.shutdown()
        collector.server_close()
        thread.join(timeout=5)


def check_configuration():
    import json
    import yaml

    compose = yaml.safe_load((ROOT / "compose.yaml").read_text(encoding="utf-8-sig"))
    settings = compose["services"]["app"]["environment"]
    expected = {
        "Observability__Enabled": "${OBSERVABILITY_ENABLED:-false}",
        "Observability__Endpoint": "${GRAFANA_CLOUD_OTLP_ENDPOINT:-}",
        "Observability__InstanceId": "${GRAFANA_CLOUD_INSTANCE_ID:-}",
        "Observability__Credential": "${GRAFANA_CLOUD_INGEST_TOKEN:-}",
        "Observability__TraceSampleRatio": "${OBSERVABILITY_TRACE_SAMPLE_RATIO:-0.1}",
    }
    assert all(settings.get(key) == value for key, value in expected.items()), "Compose setting mismatch"
    example = (ROOT / "app.env.example").read_text(encoding="utf-8-sig")
    for value in expected.values():
        variable = value[2:].split(":", 1)[0]
        assert any(line.startswith(variable + "=") for line in example.splitlines()), "Missing example setting"
    dashboard = json.loads((ROOT / "deployment/grafana/zombie-survival-overview.json").read_text(encoding="utf-8"))
    assert len(dashboard["panels"]) == 6
    assert len({panel["id"] for panel in dashboard["panels"]}) == 6
    print("PASS: Compose YAML, five environment mappings, environment example and dashboard JSON")


if __name__ == "__main__":
    if sys.argv[1:] == ["--config-only"]:
        check_configuration()
    else:
        main()
