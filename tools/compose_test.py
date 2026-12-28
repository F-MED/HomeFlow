"""Live HTTP and restart checks on the isolated Actions project."""
import base64
import json
import uuid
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


def change(action, data):
    rev = json.loads(call("/api/home"))["revision"]
    call("/api/change", {"change": {"request": str(uuid.uuid4()), "revision": rev,
                                   "action": action, "data": data}})


# A synthetic one-pixel PNG exercises binary storage separately from the board.
pixel = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")
upload = Request("http://127.0.0.1:5080/api/photo", pixel,
                 {"X-HomeFlow": "1", "Content-Type": "image/png"})
with client.open(upload, timeout=5) as response:
    photo = json.load(response)["id"]
change("task", {"title": "Test restore", "due": "2027-06-01T17:00", "owner": "Admin", "photo": photo})
item = str(uuid.uuid4())
change("item", {"id": item, "name": "Oats", "quantity": 2, "unit": "kg", "category": "Food"})
change("purchase", {"id": item, "bought": True})
change("equipment", {"name": "AC", "service": "Filter", "due": "2027-06-10T10:15", "days": 90})
subprocess.run(["docker", "compose", "restart", "app"], check=True)
ready()
pair()
assert json.loads(call("/api/home"))["tasks"][0]["title"] == "Test restore"
print("Private routes isolated and state persisted across a restart.")
