"""Live HTTP and restart checks on the isolated Actions project."""
import json
import os
import subprocess
import time
from http.cookiejar import CookieJar
from urllib.request import Request, build_opener, HTTPCookieProcessor
from urllib.error import HTTPError, URLError

client = build_opener(HTTPCookieProcessor(CookieJar()))


def call(path, value=None, port=5080):
    body = None if value is None else json.dumps(value).encode()
    headers = {"X-HomeFlow": "1", "Content-Type": "application/json"}
    with client.open(Request(f"http://127.0.0.1:{port}{path}", body, headers), timeout=5) as r:
        return r.read()


def ready():
    for _ in range(75):
        try:
            if json.loads(call("/health"))["ok"]:
                return
        except (URLError, OSError):
            time.sleep(2)
    raise TimeoutError("API startup")


def pair():
    call("/api/pair", {"key": os.environ["PAIR_KEY"]})


ready()
assert b"hf-app" in call("/")
assert b"HomeFlow" in call("/app.js")
try:
    call("/api/home", port=5081)
    raise AssertionError("Private route reachable through webhook gateway")
except HTTPError as error:
    assert error.code == 404
pair()
call("/api/change", {"change": {"request": "09cb5998-4843-4814-8d49-b7a4e76fafbd",
     "revision": 0, "action": "task",
     "data": {"title": "Test restore", "due": "2027-06-01T17:00", "owner": "Admin"}}})
subprocess.run(["docker", "compose", "restart", "app"], check=True)
ready()
pair()
assert json.loads(call("/api/home"))["tasks"][0]["title"] == "Test restore"
print("Private routes isolated and state persisted across a restart.")
