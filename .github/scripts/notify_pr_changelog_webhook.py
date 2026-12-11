#!/usr/bin/env python3
import json
import os
import re
import sys
import urllib.error
import urllib.parse
import urllib.request
import uuid
from datetime import datetime, timezone

COMMENT_RE = re.compile(r"<!--.*?-->", re.DOTALL)
HEADER_LINE_RE = re.compile(r"^\s*(?::cl:|🆑)\s*(.*)$", re.I)
ENTRY_RE = re.compile(
    r"^\s*[*-]?\s*(add|remove|tweak|fix|upstream|sponsor)\s*:\s*(.+)$",
    re.I,
)
VIDEO_URL_RE = re.compile(r"https?://[^\s<>()]+\.mp4\b", re.I)
VIDEO_MAX_BYTES = 9 * 1024 * 1024
# Only fetch attachments from our own host: PR body is user-controlled and this
# job runs with the webhook secret, so arbitrary URLs would be an SSRF hole.
VIDEO_HOSTS = ("ministation.ru", "www.ministation.ru")

EMOJI = {
    "add": ":new:",
    "remove": ":no_entry_sign:",
    "tweak": ":hammer_pick:",
    "fix": ":bug:",
    "upstream": "⚡",
}

ROLE_PING_DEFAULT = "1500334396283162684"
MONETKS_EMOJI_ID_DEFAULT = "1492181985420902610"
EMBED_COLOR = 0xFFF183


def monetks_emoji() -> str:
    eid = (os.environ.get("DISCORD_MONETKS_EMOJI_ID") or MONETKS_EMOJI_ID_DEFAULT).strip()
    return f"<:monetks:{eid}>"


def entry_icon(typ: str) -> str:
    if typ == "sponsor":
        return monetks_emoji()
    return EMOJI.get(typ, ":white_check_mark:")


def parse_body(body: str):
    body = COMMENT_RE.sub("", body or "")
    lines = body.splitlines()
    start = None
    tail = ""
    for i, line in enumerate(lines):
        m = HEADER_LINE_RE.match(line)
        if m:
            start = i
            tail = (m.group(1) or "").strip()
            break
    if start is None:
        return None, []

    author = tail
    entries = []
    i = start + 1
    while i < len(lines):
        raw = lines[i]
        s = raw.strip()
        if not s:
            i += 1
            continue
        em = ENTRY_RE.match(raw)
        if em:
            entries.append((em.group(1).lower(), em.group(2).strip()))
            i += 1
            continue
        if not author and not entries and not re.match(r"^\s*[-*]", raw):
            author = s
            i += 1
            continue
        break

    return author, entries


def build_embed_description(entries: list) -> str:
    lines = []
    for typ, text in entries:
        icon = entry_icon(typ)
        lines.append(f"{icon} {text}")
    return "\n".join(lines)


def find_video_url(body: str):
    body = COMMENT_RE.sub("", body or "")
    match = VIDEO_URL_RE.search(body)
    return match.group(0) if match else None


def is_trusted_video_url(url: str) -> bool:
    parsed = urllib.parse.urlparse(url)
    return parsed.scheme == "https" and parsed.hostname in VIDEO_HOSTS


def download_video(url: str, ua: str):
    req = urllib.request.Request(url, headers={"User-Agent": ua})
    with urllib.request.urlopen(req, timeout=60) as resp:
        data = resp.read(VIDEO_MAX_BYTES + 1)
    if not data or len(data) > VIDEO_MAX_BYTES:
        return None
    return data


def post_payload(webhook: str, payload_obj: dict, ua: str):
    payload = json.dumps(payload_obj).encode("utf-8")
    req = urllib.request.Request(
        webhook,
        data=payload,
        headers={"Content-Type": "application/json", "User-Agent": ua},
        method="POST",
    )
    urllib.request.urlopen(req, timeout=30)


def post_payload_with_video(webhook: str, payload_obj: dict, video_url: str, data: bytes, ua: str):
    name = os.path.basename(urllib.parse.urlparse(video_url).path) or "demo.mp4"
    boundary = "----MiniStationWebhook" + uuid.uuid4().hex
    body = bytearray()
    body += f"--{boundary}\r\n".encode("utf-8")
    body += b'Content-Disposition: form-data; name="payload_json"\r\n'
    body += b"Content-Type: application/json\r\n\r\n"
    body += json.dumps(payload_obj).encode("utf-8")
    body += b"\r\n"
    body += f"--{boundary}\r\n".encode("utf-8")
    body += f'Content-Disposition: form-data; name="files[0]"; filename="{name}"\r\n'.encode("utf-8")
    body += b"Content-Type: video/mp4\r\n\r\n"
    body += data
    body += b"\r\n"
    body += f"--{boundary}--\r\n".encode("utf-8")
    req = urllib.request.Request(
        webhook,
        data=bytes(body),
        headers={
            "Content-Type": f"multipart/form-data; boundary={boundary}",
            "User-Agent": ua,
        },
        method="POST",
    )
    urllib.request.urlopen(req, timeout=60)


def build_payload(date_str: str, pr_url: str, author: str, entries: list, role_id: str) -> dict:
    title = f"— {date_str} {monetks_emoji()} Мини-станция (by {author})"
    desc = build_embed_description(entries)
    return {
        "content": f"<@&{role_id}>",
        "allowed_mentions": {"roles": [role_id]},
        "embeds": [
            {
                "title": title[:256],
                "url": pr_url,
                "description": desc[:4096],
                "color": EMBED_COLOR,
            }
        ],
    }


def main():
    body = os.environ.get("PR_BODY", "")
    pr_author = os.environ.get("PR_AUTHOR", "unknown")
    pr_url = os.environ.get("PR_HTML_URL", "")
    webhook = (os.environ.get("CHANNEL_WEBHOOK_URL") or "").strip()

    author, entries = parse_body(body)
    if author is None or not entries:
        print("No :cl: changelog entries in PR body; skip webhook.")
        return

    if not webhook:
        print("::error::Set repository secret CHANNEL_WEBHOOK_URL", file=sys.stderr)
        sys.exit(1)

    display_author = author.strip() if author.strip() else pr_author
    role_id = (os.environ.get("NOTIFY_ROLE_ID") or "").strip() or ROLE_PING_DEFAULT
    now = datetime.now(timezone.utc)
    date_str = now.strftime("%d/%m/%y")
    payload_obj = build_payload(date_str, pr_url, display_author, entries, role_id)

    repo = os.environ.get("GITHUB_REPOSITORY", "github.com")
    ua = f"MiniStation-ChangelogNotify/1.0 (+https://github.com/{repo})"
    video_url = find_video_url(body)
    if video_url:
        embed = payload_obj["embeds"][0]
        embed["description"] = (embed["description"] + f"\n\nВидео: {video_url}")[:4096]

    if video_url and is_trusted_video_url(video_url):
        video = None
        try:
            video = download_video(video_url, ua)
        except (urllib.error.URLError, OSError) as e:
            print(f"Video download failed: {e}", file=sys.stderr)
        if video:
            try:
                post_payload_with_video(webhook, payload_obj, video_url, video, ua)
                print(f"Posted webhook with video attachment ({len(video)} bytes).")
                return
            except urllib.error.HTTPError as e:
                print(e.read().decode("utf-8", errors="replace"), file=sys.stderr)
                print("Video upload failed, posting link only.", file=sys.stderr)

    try:
        post_payload(webhook, payload_obj, ua)
    except urllib.error.HTTPError as e:
        print(e.read().decode("utf-8", errors="replace"), file=sys.stderr)
        raise


if __name__ == "__main__":
    main()
