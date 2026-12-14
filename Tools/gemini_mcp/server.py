"""gemini-bridge: Claude Code에서 Gemini API를 부르는 MCP 서버 (HOMEBOUND용).

도구
  ask_gemini                코드·기획 질의응답 (파일 내용을 함께 보낼 수 있다)
  generate_vfx_image        나노바나나 3로 2D VFX PNG를 만들어 Assets/StreamingAssets/Art/VFX 에 저장
  review_image_with_gemini  스크린샷·VFX의 톤앤매너 검수

설정 (환경변수)
  GEMINI_API_KEY        필수. 사용자 환경변수에서 읽는다 (코드나 설정 파일에 적지 않는다)
  GEMINI_TEXT_MODEL     기본 gemini-3.8-flash
  GEMINI_IMAGE_MODEL    기본 gemini-nano-banana-3 (Nano Banana 3)
  HOMEBOUND_ROOT        기본 이 파일 기준 ../.. (C:/works/1208/HOMEBOUND)
"""
import io
import os
import sys
from pathlib import Path

try:
    from mcp.server.fastmcp import FastMCP            # mcp 1.x
except ImportError:
    from mcp.server.mcpserver import MCPServer as FastMCP   # mcp 2.x: FastMCP가 MCPServer로 이름이 바뀌었다 (쓰는 법은 같다)

ROOT = Path(os.environ.get("HOMEBOUND_ROOT", Path(__file__).resolve().parents[2]))
VFX_DIR = ROOT / "Assets" / "StreamingAssets" / "Art" / "VFX"
TEXT_MODEL = os.environ.get("GEMINI_TEXT_MODEL", "gemini-3.8-flash")
IMAGE_MODEL = os.environ.get("GEMINI_IMAGE_MODEL", "gemini-nano-banana-3")
ASPECTS = {"1:1", "2:3", "3:2", "3:4", "4:3", "4:5", "5:4", "9:16", "16:9", "21:9"}
MAX_CONTEXT_CHARS = 400_000   # 함께 보내는 파일 내용 상한 (너무 큰 파일은 잘라 보낸다)

# 기존 VFX(검은 바탕 Additive 텍스처)와 같은 규칙. 생성 프롬프트 뒤에 항상 붙인다.
VFX_STYLE = (
    "Game VFX sprite texture for additive blending: the effect glows on a pure solid black background "
    "(#000000, no gradient, no vignette, no floor, no scene). Centered, fully inside the frame with black margin "
    "on every side, nothing cut off at the edges. Bright saturated core fading smoothly to black. "
    "Clean stylized sci-fi space look matching a semi-realistic space mining game. "
    "No text, no letters, no logo, no watermark, no frame, no border."
)

mcp = FastMCP("gemini-bridge")
_client = None
import threading
_client_lock = threading.Lock()   # 여러 요청이 한꺼번에 와도 클라이언트를 한 번만 만든다 (두 개가 만들어지면 하나가 닫히며 "client has been closed" 오류가 났다)


def client():
    global _client
    with _client_lock:
        return _make_client()


def _make_client():
    global _client
    if _client is None:
        key = os.environ.get("GEMINI_API_KEY") or os.environ.get("GOOGLE_API_KEY")
        if not key and sys.platform == "win32":
            # 사용자 환경변수에만 있고 이 프로세스에 안 넘어온 경우 (앱이 켜진 뒤에 키를 설정했을 때)
            try:
                import winreg
                with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as k:
                    key = winreg.QueryValueEx(k, "GEMINI_API_KEY")[0]
            except OSError:
                key = None
        if not key:
            raise RuntimeError("GEMINI_API_KEY 환경변수가 없습니다.")
        from google import genai
        _client = genai.Client(api_key=key)
    return _client


def _resolve(path_str: str) -> Path:
    p = Path(path_str)
    return p if p.is_absolute() else (ROOT / p)


def _read_image(path: Path):
    from google.genai import types
    mime = {".png": "image/png", ".jpg": "image/jpeg", ".jpeg": "image/jpeg", ".webp": "image/webp"}.get(path.suffix.lower())
    if mime is None:
        raise ValueError(f"이미지 형식이 아닙니다: {path}")
    return types.Part.from_bytes(data=path.read_bytes(), mime_type=mime)


@mcp.tool()
def ask_gemini(prompt: str, context_file_paths: list[str] | None = None) -> str:
    """Gemini에게 코드·기획 질문을 한다. context_file_paths의 텍스트 파일 내용을 함께 보낸다
    (상대 경로는 HOMEBOUND 프로젝트 폴더 기준). Gemini의 답을 그대로 돌려준다."""
    parts = []
    used = 0
    for fp in context_file_paths or []:
        path = _resolve(fp)
        if not path.is_file():
            parts.append(f"[파일 없음: {fp}]")
            continue
        text = path.read_text(encoding="utf-8", errors="replace")
        room = MAX_CONTEXT_CHARS - used
        if room <= 0:
            parts.append(f"[생략: {fp} — 보낼 수 있는 분량을 넘었습니다]")
            continue
        if len(text) > room:
            text = text[:room] + "\n[...이하 생략]"
        used += len(text)
        parts.append(f"===== {path.relative_to(ROOT) if path.is_relative_to(ROOT) else path} =====\n{text}")
    parts.append(prompt)
    resp = client().models.generate_content(model=TEXT_MODEL, contents="\n\n".join(parts))
    return resp.text or "(빈 응답)"


@mcp.tool()
def generate_vfx_image(prompt: str, output_filename: str, aspect_ratio: str = "1:1",
                       reference_image_path: str | None = None, overwrite: bool = False) -> str:
    """나노바나나 3(Gemini 이미지 모델)로 2D VFX 텍스처를 만들어
    Assets/StreamingAssets/Art/VFX/<output_filename> 에 PNG로 저장한다.
    검은 바탕 Additive용 규칙을 프롬프트에 자동으로 붙인다. reference_image_path를 주면 그 그림을 참고한다.
    같은 이름의 파일이 있으면 overwrite=True일 때만 덮어쓴다. 저장한 경로와 크기를 돌려준다."""
    from google.genai import types
    from PIL import Image

    name = Path(output_filename).name
    if not name.lower().endswith(".png"):
        name += ".png"
    out = VFX_DIR / name
    if out.exists() and not overwrite:
        return f"이미 있는 파일이라 저장하지 않았습니다: {out} (덮어쓰려면 overwrite=True)"
    if aspect_ratio not in ASPECTS:
        return f"지원하지 않는 비율입니다: {aspect_ratio} (가능: {', '.join(sorted(ASPECTS))})"

    contents = []
    if reference_image_path:
        ref = _resolve(reference_image_path)
        if not ref.is_file():
            return f"참고 이미지가 없습니다: {ref}"
        contents.append(_read_image(ref))
    contents.append(f"{prompt}\n\n{VFX_STYLE}")

    resp = client().models.generate_content(
        model=IMAGE_MODEL,
        contents=contents,
        config=types.GenerateContentConfig(
            response_modalities=["IMAGE"],
            image_config=types.ImageConfig(aspect_ratio=aspect_ratio),
        ),
    )
    data = None
    for cand in resp.candidates or []:
        for part in (cand.content.parts if cand.content else []) or []:
            if part.inline_data and part.inline_data.data:
                data = part.inline_data.data
                break
        if data:
            break
    if not data:
        reason = resp.candidates[0].finish_reason if resp.candidates else "응답 없음"
        return f"이미지를 받지 못했습니다 ({reason}). 프롬프트를 바꿔 다시 시도하세요."

    img = Image.open(io.BytesIO(data)).convert("RGB")   # Additive용: 알파 없이 검은 바탕 RGB
    VFX_DIR.mkdir(parents=True, exist_ok=True)
    img.save(out, "PNG", optimize=True)
    return f"저장: {out} ({img.width}x{img.height}, {out.stat().st_size // 1024} KB, 모델 {IMAGE_MODEL})"


@mcp.tool()
def review_image_with_gemini(image_path: str, question: str) -> str:
    """Gemini에게 이미지(스크린샷·VFX)를 보여 주고 질문한다. 톤앤매너, 검은 바탕·잘림·워터마크 여부,
    게임 화면과 어울리는지 같은 검수에 쓴다. 상대 경로는 HOMEBOUND 프로젝트 폴더 기준."""
    path = _resolve(image_path)
    if not path.is_file():
        return f"이미지가 없습니다: {path}"
    resp = client().models.generate_content(model=TEXT_MODEL, contents=[_read_image(path), question])
    return resp.text or "(빈 응답)"


if __name__ == "__main__":
    mcp.run()
