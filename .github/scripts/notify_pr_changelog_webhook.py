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
IMAGE_RE = re.compile(r"!\[[^\]]*\]\((https?://[^)\s]+)\)")
MAX_MEDIA_BYTES = 8 * 1024 * 1024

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
LOGO_URL = "https://ministation.ru/static/logo.png?v=tg9"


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


def build_payload(date_str: str, pr_url: str, author: str, entries: list, role_id: str) -> dict:
    title = f"- {date_str} {monetks_emoji()} ТГ Станция (by {author})"
    desc = build_embed_description(entries)
    return {
        "content": f"<@&{role_id}>",
        "username": "ТГ Станция",
        "avatar_url": LOGO_URL,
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


def find_media_url(body: str):
    for url in IMAGE_RE.findall(body or ""):
        host = (urllib.parse.urlparse(url).hostname or "").lower()
        if host == "img.shields.io":
            continue
        return url
    return None


def fetch_media(url: str, user_agent: str):
    try:
        req = urllib.request.Request(url, headers={"User-Agent": user_agent})
        with urllib.request.urlopen(req, timeout=30) as resp:
            content_type = (resp.headers.get("Content-Type") or "").split(";")[0].strip().lower()
            data = resp.read(MAX_MEDIA_BYTES + 1)
    except (urllib.error.URLError, OSError, ValueError) as e:
        print(f"Media download failed: {e}", file=sys.stderr)
        return None

    if not data or len(data) > MAX_MEDIA_BYTES:
        print("Media is empty or too large; sending changelog without it.", file=sys.stderr)
        return None
    if not content_type.startswith("image/"):
        print(f"Media is not an image ({content_type}); sending changelog without it.", file=sys.stderr)
        return None

    filename = url.split("?")[0].rstrip("/").rsplit("/", 1)[-1] or "media"
    filename = re.sub(r"[^A-Za-z0-9._-]", "_", filename)[:100]
    if "." not in filename:
        filename += ".png"
    return data, filename, content_type


def post_json(webhook: str, payload_obj: dict, user_agent: str):
    payload = json.dumps(payload_obj).encode("utf-8")
    req = urllib.request.Request(
        webhook,
        data=payload,
        headers={"Content-Type": "application/json", "User-Agent": user_agent},
        method="POST",
    )
    urllib.request.urlopen(req, timeout=30)


def post_with_media(webhook: str, payload_obj: dict, media, user_agent: str):
    data, filename, content_type = media
    boundary = "----tgstationWebhook" + uuid.uuid4().hex
    payload = json.dumps(payload_obj).encode("utf-8")
    body = b"".join(
        [
            f"--{boundary}\r\nContent-Disposition: form-data; name=\"payload_json\"\r\n\r\n".encode("utf-8"),
            payload,
            b"\r\n",
            (
                f"--{boundary}\r\nContent-Disposition: form-data; name=\"files[0]\"; filename=\"{filename}\"\r\n"
                f"Content-Type: {content_type}\r\n\r\n"
            ).encode("utf-8"),
            data,
            b"\r\n",
            f"--{boundary}--\r\n".encode("utf-8"),
        ]
    )
    req = urllib.request.Request(
        webhook,
        data=body,
        headers={"Content-Type": f"multipart/form-data; boundary={boundary}", "User-Agent": user_agent},
        method="POST",
    )
    urllib.request.urlopen(req, timeout=60)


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
    repo = os.environ.get("GITHUB_REPOSITORY", "github.com")
    ua = f"tgstation-ChangelogNotify/1.0 (+https://github.com/{repo})"
    media = None
    media_url = find_media_url(body)
    if media_url:
        media = fetch_media(media_url, ua)

    payload_obj = build_payload(date_str, pr_url, display_author, entries, role_id)
    if media is not None:
        payload_obj["embeds"][0]["image"] = {"url": f"attachment://{media[1]}"}
        print(f"Attaching media {media[1]} ({len(media[0])} bytes, {media[2]})")
    else:
        print("No media image found in the PR body, sending changelog without an attachment.")

    try:
        if media is not None:
            post_with_media(webhook, payload_obj, media, ua)
        else:
            post_json(webhook, payload_obj, ua)
    except urllib.error.HTTPError as e:
        print(e.read().decode("utf-8", errors="replace"), file=sys.stderr)
        raise


if __name__ == "__main__":
    main()
