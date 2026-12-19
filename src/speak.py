"""Invoked only on demand. Read one UTF-8 utterance, emit MP3 bytes."""
import asyncio
import sys
from urllib.request import getproxies

import edge_tts

async def render(text):
    proxy = getproxies().get("https")
    speech = edge_tts.Communicate(text, "zh-CN-XiaoxiaoNeural", proxy=proxy,
                                  connect_timeout=5, receive_timeout=7)
    async for msg in speech.stream():
        if msg["type"] == "audio":
            sys.stdout.buffer.write(msg["data"])

if __name__ == "__main__":
    asyncio.run(render(sys.stdin.buffer.read(1024).decode("utf-8").strip()))
