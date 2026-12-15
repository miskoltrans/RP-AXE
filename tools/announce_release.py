"""Post a GitHub release to the RP-AXE Discord's #announcements.

Run by .github/workflows/discord-release.yml when a release is published. By hand:

    python tools/announce_release.py v0.9.4 --print     # show the message, post nothing
    DISCORD_RELEASE_WEBHOOK=... python tools/announce_release.py v0.9.4

The release notes are cut before their Install section and to Discord's 2,000-character limit, at a
paragraph boundary; the message ends with a link to the full notes. Needs `gh` (authenticated).
"""
import argparse
import json
import os
import re
import subprocess
import sys
import urllib.request

LIMIT = 2000
PING_ROLE = os.environ.get("DISCORD_PING_ROLE", "1582453205831524534")   # @Release-ping
REPO = os.environ.get("GITHUB_REPOSITORY", "miskoltrans/RP-AXE")


def release(tag):
    out = subprocess.check_output(["gh", "release", "view", tag, "--repo", REPO, "--json", "name,body,url"])
    return json.loads(out)


def notes(body, room):
    """The release notes up to their Install section, whole paragraphs only, within `room` characters."""
    body = body.replace("\r\n", "\n").strip()
    m = re.search(r"^#{1,6}\s*install", body, re.I | re.M)
    if m:
        body = body[:m.start()].rstrip()
    if len(body) <= room:
        return body
    paras = body.split("\n\n")
    while len(paras) > 1 and len("\n\n".join(paras)) > room:
        paras.pop()
    text = "\n\n".join(paras)
    if len(text) > room:            # one giant paragraph: cut at a word
        text = text[:room - 1].rsplit(" ", 1)[0] + "…"
    return text


def message(r):
    head = f"<@&{PING_ROLE}> **{r['name']}** is out."
    tail = f"**Downloads, install steps and full notes:** <{r['url']}>"
    room = LIMIT - len(head) - len(tail) - 4
    return f"{head}\n\n{notes(r['body'], room)}\n\n{tail}"


def post(text):
    url = os.environ["DISCORD_RELEASE_WEBHOOK"].strip() + "?wait=true"
    payload = {"content": text, "allowed_mentions": {"roles": [PING_ROLE]}, "flags": 4}   # 4 = no link previews
    req = urllib.request.Request(url, data=json.dumps(payload).encode(), method="POST",
                                 headers={"Content-Type": "application/json", "User-Agent": "RP-AXE-release-announcer"})
    with urllib.request.urlopen(req) as resp:
        print("posted message", json.load(resp)["id"])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("tag")
    ap.add_argument("--print", action="store_true", help="show the message, post nothing")
    a = ap.parse_args()
    text = message(release(a.tag))
    if a.print:
        sys.stdout.reconfigure(encoding="utf-8")
        print(text)
        print(f"\n[{len(text)} characters]")
    else:
        post(text)


if __name__ == "__main__":
    main()
