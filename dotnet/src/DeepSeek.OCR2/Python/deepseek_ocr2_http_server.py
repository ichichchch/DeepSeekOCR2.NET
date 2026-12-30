from __future__ import annotations

import argparse
import base64
import json
import os
import shutil
import tempfile
import threading
import time
import traceback
import warnings
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

# The pinned upstream model triggers benign Python warnings on every run
# (torch autocast device_type on CPU, generation-config temperature hints).
# They only pollute the console echo; real failures raise exceptions instead.
warnings.filterwarnings("ignore")


_TOKENIZER = None
_MODEL = None
_MODEL_LOCK = threading.Lock()
_INFER_LOCK = threading.Lock()


def _progress(message: str):
    print(f"[deepseek-ocr2] {message}", flush=True)


def _canonical_device(device: str | None) -> str:
    if not device:
        return "cpu"
    d = str(device).strip().lower()
    if d.startswith("cuda"):
        return "cuda"
    if d.startswith("cpu"):
        return "cpu"
    return d


def _patch_torch_device_redirection(torch, target_device: str, force_dtype=None):
    target = torch.device(target_device)

    tensor_cuda = getattr(torch.Tensor, "cuda", None)
    module_cuda = getattr(torch.nn.Module, "cuda", None)
    tensor_to = getattr(torch.Tensor, "to", None)
    module_to = getattr(torch.nn.Module, "to", None)
    tensor_half = getattr(torch.Tensor, "half", None)
    module_half = getattr(torch.nn.Module, "half", None)
    tensor_bfloat16 = getattr(torch.Tensor, "bfloat16", None)
    module_bfloat16 = getattr(torch.nn.Module, "bfloat16", None)

    def _rewrite_dtype(d):
        if force_dtype is None:
            return d
        if d in (getattr(torch, "float16", None), getattr(torch, "bfloat16", None)):
            return force_dtype
        return d

    if tensor_cuda is not None and not hasattr(torch.Tensor.cuda, "_deepseek_ocr2_patched"):
        def _tensor_cuda(self, *args, **kwargs):
            return self.to(target)
        _tensor_cuda._deepseek_ocr2_patched = True
        _tensor_cuda._deepseek_ocr2_original = tensor_cuda
        torch.Tensor.cuda = _tensor_cuda

    if module_cuda is not None and not hasattr(torch.nn.Module.cuda, "_deepseek_ocr2_patched"):
        def _module_cuda(self, *args, **kwargs):
            return self.to(target)
        _module_cuda._deepseek_ocr2_patched = True
        _module_cuda._deepseek_ocr2_original = module_cuda
        torch.nn.Module.cuda = _module_cuda

    if tensor_to is not None and not hasattr(torch.Tensor.to, "_deepseek_ocr2_patched"):
        def _tensor_to(self, *args, **kwargs):
            if target.type == "cpu":
                if args:
                    a0 = args[0]
                    if isinstance(a0, str) and a0.lower().startswith("cuda"):
                        args = (target,) + tuple(args[1:])
                    elif isinstance(a0, torch.device) and a0.type == "cuda":
                        args = (target,) + tuple(args[1:])
                    if args and isinstance(args[0], torch.dtype):
                        args = (_rewrite_dtype(args[0]),) + tuple(args[1:])
                    elif len(args) >= 2 and isinstance(args[1], torch.dtype):
                        args = (args[0], _rewrite_dtype(args[1])) + tuple(args[2:])
                if "device" in kwargs:
                    d = kwargs.get("device")
                    if isinstance(d, str) and d.lower().startswith("cuda"):
                        kwargs["device"] = target
                    elif isinstance(d, torch.device) and d.type == "cuda":
                        kwargs["device"] = target
                if "dtype" in kwargs:
                    kwargs["dtype"] = _rewrite_dtype(kwargs.get("dtype"))
            return tensor_to(self, *args, **kwargs)
        _tensor_to._deepseek_ocr2_patched = True
        _tensor_to._deepseek_ocr2_original = tensor_to
        torch.Tensor.to = _tensor_to

    if module_to is not None and not hasattr(torch.nn.Module.to, "_deepseek_ocr2_patched"):
        def _module_to(self, *args, **kwargs):
            if target.type == "cpu":
                if args:
                    a0 = args[0]
                    if isinstance(a0, str) and a0.lower().startswith("cuda"):
                        args = (target,) + tuple(args[1:])
                    elif isinstance(a0, torch.device) and a0.type == "cuda":
                        args = (target,) + tuple(args[1:])
                    if args and isinstance(args[0], torch.dtype):
                        args = (_rewrite_dtype(args[0]),) + tuple(args[1:])
                    elif len(args) >= 2 and isinstance(args[1], torch.dtype):
                        args = (args[0], _rewrite_dtype(args[1])) + tuple(args[2:])
                if "device" in kwargs:
                    d = kwargs.get("device")
                    if isinstance(d, str) and d.lower().startswith("cuda"):
                        kwargs["device"] = target
                    elif isinstance(d, torch.device) and d.type == "cuda":
                        kwargs["device"] = target
                if "dtype" in kwargs:
                    kwargs["dtype"] = _rewrite_dtype(kwargs.get("dtype"))
            return module_to(self, *args, **kwargs)
        _module_to._deepseek_ocr2_patched = True
        _module_to._deepseek_ocr2_original = module_to
        torch.nn.Module.to = _module_to

    if tensor_half is not None and not hasattr(torch.Tensor.half, "_deepseek_ocr2_patched"):
        def _tensor_half(self, *args, **kwargs):
            if target.type == "cpu" and force_dtype is not None:
                return self.to(dtype=force_dtype)
            return tensor_half(self, *args, **kwargs)
        _tensor_half._deepseek_ocr2_patched = True
        _tensor_half._deepseek_ocr2_original = tensor_half
        torch.Tensor.half = _tensor_half

    if module_half is not None and not hasattr(torch.nn.Module.half, "_deepseek_ocr2_patched"):
        def _module_half(self, *args, **kwargs):
            if target.type == "cpu" and force_dtype is not None:
                return self.to(dtype=force_dtype)
            return module_half(self, *args, **kwargs)
        _module_half._deepseek_ocr2_patched = True
        _module_half._deepseek_ocr2_original = module_half
        torch.nn.Module.half = _module_half

    if tensor_bfloat16 is not None and not hasattr(torch.Tensor.bfloat16, "_deepseek_ocr2_patched"):
        def _tensor_bfloat16(self, *args, **kwargs):
            if target.type == "cpu" and force_dtype is not None:
                return self.to(dtype=force_dtype)
            return tensor_bfloat16(self, *args, **kwargs)
        _tensor_bfloat16._deepseek_ocr2_patched = True
        _tensor_bfloat16._deepseek_ocr2_original = tensor_bfloat16
        torch.Tensor.bfloat16 = _tensor_bfloat16

    if module_bfloat16 is not None and not hasattr(torch.nn.Module.bfloat16, "_deepseek_ocr2_patched"):
        def _module_bfloat16(self, *args, **kwargs):
            if target.type == "cpu" and force_dtype is not None:
                return self.to(dtype=force_dtype)
            return module_bfloat16(self, *args, **kwargs)
        _module_bfloat16._deepseek_ocr2_patched = True
        _module_bfloat16._deepseek_ocr2_original = module_bfloat16
        torch.nn.Module.bfloat16 = _module_bfloat16


def _is_attn_impl_error(ex: Exception) -> bool:
    if isinstance(ex, TypeError):
        return True
    msg = str(ex).lower()
    return any(k in msg for k in ("attn", "attention", "flash"))


def _resolve_torch_dtype(torch, device: str, dtype: str | None):
    # CPU keeps float32 unless the caller explicitly opts into bfloat16;
    # float16 stays GPU-only because CPU kernels for it are slow and incomplete.
    d = (dtype or "").strip().lower()
    if d == "bfloat16":
        return torch.bfloat16
    if d == "float16" and device == "cuda":
        return torch.float16
    return torch.float32


def _limit_cpu_threads(torch):
    raw = os.getenv("DEEPSEEK_OCR2_CPU_THREADS", "").strip()
    if not raw:
        return
    try:
        n = int(raw)
    except ValueError:
        return
    if n > 0:
        torch.set_num_threads(n)


def _wrap_memory_limit_error(ex: BaseException) -> BaseException:
    # Windows os error 1455 = commit limit (RAM + page file) exhausted while
    # loading the weights; the bare OSError gives no usable cause.
    if getattr(ex, "winerror", None) == 1455 or "1455" in str(ex):
        wrapped = RuntimeError(
            "not enough memory to load the model (Windows os error 1455: "
            "the paging file is too small for this operation). "
            "Close memory-heavy applications or enlarge the Windows page file; "
            "on CPU, 'bfloat16' weights halve the memory footprint. "
            f"Original error: {ex}"
        )
        wrapped.__cause__ = ex
        return wrapped
    return ex


def _load_model(model_name: str, device: str, dtype: str, attn_impl: str | None):
    global _TOKENIZER, _MODEL
    if _TOKENIZER is not None and _MODEL is not None:
        return _TOKENIZER, _MODEL

    with _MODEL_LOCK:
        if _TOKENIZER is not None and _MODEL is not None:
            return _TOKENIZER, _MODEL
        return _load_model_locked(model_name, device, dtype, attn_impl)


def _load_model_locked(model_name: str, device: str, dtype: str, attn_impl: str | None):
    global _TOKENIZER, _MODEL
    fake = os.getenv("DEEPSEEK_OCR2_FAKE", "").strip().lower()
    if fake in ("1", "true", "yes", "on"):
        class _FakeTokenizer:
            pass

        class _FakeModel:
            def eval(self):
                return self

            def cuda(self, *args, **kwargs):
                return self

            def cpu(self, *args, **kwargs):
                return self

            def to(self, *args, **kwargs):
                return self

            def infer(self, tokenizer, prompt="", image_file="", output_path="", base_size=1024, image_size=768, crop_mode=True, save_results=False, eval_mode=False, **kwargs):
                if not os.path.isfile(image_file):
                    raise FileNotFoundError(image_file)
                delay_ms = int(os.getenv("DEEPSEEK_OCR2_FAKE_DELAY_MS", "0") or "0")
                if delay_ms > 0:
                    time.sleep(delay_ms / 1000.0)
                if eval_mode:
                    return prompt
                if save_results and output_path:
                    os.makedirs(output_path, exist_ok=True)
                    with open(os.path.join(output_path, "result.mmd"), "w", encoding="utf-8") as f:
                        f.write(prompt)
                return None

        tokenizer = _FakeTokenizer()
        model = _FakeModel()
        _TOKENIZER = tokenizer
        _MODEL = model
        return tokenizer, model

    from transformers import AutoModel, AutoTokenizer
    from transformers.utils import logging as _hf_logging
    import torch
    # The pinned model pairs the deepseek_vl_v2 config with the DeepseekOCR2
    # model class, so transformers logs a benign "You are using a model of
    # type ..." warning on every load. Warning-level library noise would only
    # pollute the console echo; errors still surface.
    _hf_logging.set_verbosity_error()
    device = _canonical_device(device)
    if device == "cuda" and not torch.cuda.is_available():
        device = "cpu"
    if device != "cuda":
        os.environ.setdefault("CUDA_VISIBLE_DEVICES", "")
        _limit_cpu_threads(torch)
    torch_dtype = _resolve_torch_dtype(torch, device, dtype)
    if device != "cuda":
        _patch_torch_device_redirection(torch, "cpu", force_dtype=torch_dtype)

    load_started = time.time()
    _progress(
        f"loading model '{model_name}' (device={device}, dtype={str(torch_dtype).replace('torch.', '')})"
    )

    tokenizer = AutoTokenizer.from_pretrained(model_name, trust_remote_code=True)

    model_kwargs = {
        "trust_remote_code": True,
        "use_safetensors": True,
        "torch_dtype": torch_dtype,
        "low_cpu_mem_usage": True,
    }
    if attn_impl:
        model_kwargs["_attn_implementation"] = attn_impl

    try:
        model = AutoModel.from_pretrained(model_name, **model_kwargs)
    except Exception as ex:
        if not attn_impl or not _is_attn_impl_error(ex):
            raise _wrap_memory_limit_error(ex)
        model_kwargs.pop("_attn_implementation", None)
        try:
            model = AutoModel.from_pretrained(model_name, **model_kwargs)
        except Exception as ex2:
            raise _wrap_memory_limit_error(ex2)

    model = model.eval()

    if device == "cuda":
        model = model.cuda()
    model = model.to(torch_dtype)

    _TOKENIZER = tokenizer
    _MODEL = model
    _progress(f"model loaded in {time.time() - load_started:.1f}s")
    return tokenizer, model


def _infer_heartbeat(stop: threading.Event, started_at: float, interval: float = 5.0):
    # CPU inference can run for minutes with no other output; a periodic
    # line keeps console windows visibly alive.
    while not stop.wait(interval):
        _progress(f"ocr running ({int(time.time() - started_at)}s)")


def _read_json_body(handler: BaseHTTPRequestHandler):
    raw_length = handler.headers.get("Content-Length", "0") or "0"
    try:
        content_length = int(raw_length)
    except ValueError:
        # Body will not be read; drop the connection after responding.
        handler.close_connection = True
        raise ValueError(f"invalid Content-Length: {raw_length!r}")
    if content_length <= 0:
        return None
    if content_length > 256 * 1024 * 1024:
        handler.close_connection = True
        raise ValueError("request body too large (max 256 MB)")
    raw = handler.rfile.read(content_length)
    return json.loads(raw.decode("utf-8"))


def _drain_request_body(handler: BaseHTTPRequestHandler) -> None:
    # Under HTTP/1.1 keep-alive the request body must be consumed before the
    # response, otherwise unread bytes desync the next request on this connection.
    try:
        remaining = int(handler.headers.get("Content-Length", "0") or 0)
    except ValueError:
        handler.close_connection = True
        return
    if remaining <= 0:
        return
    if remaining > 1024 * 1024:
        handler.close_connection = True
        return
    while remaining > 0:
        chunk = handler.rfile.read(min(remaining, 65536))
        if not chunk:
            handler.close_connection = True
            return
        remaining -= len(chunk)


def _send_json(handler: BaseHTTPRequestHandler, status: int, payload: dict):
    raw = json.dumps(payload, ensure_ascii=False).encode("utf-8")
    handler.send_response(status)
    handler.send_header("Content-Type", "application/json; charset=utf-8")
    handler.send_header("Content-Length", str(len(raw)))
    handler.end_headers()
    handler.wfile.write(raw)


def _image_suffix(image_bytes: bytes) -> str:
    if image_bytes.startswith(b"\x89PNG\r\n\x1a\n"):
        return ".png"
    if image_bytes.startswith(b"\xff\xd8\xff"):
        return ".jpg"
    if image_bytes.startswith(b"BM"):
        return ".bmp"
    if image_bytes.startswith((b"GIF87a", b"GIF89a")):
        return ".gif"
    if image_bytes.startswith(b"RIFF") and image_bytes[8:12] == b"WEBP":
        return ".webp"
    if image_bytes.startswith((b"II*\x00", b"MM\x00*")):
        return ".tiff"
    return ".png"


class _Handler(BaseHTTPRequestHandler):
    # Keep-alive avoids a close/reconnect race with .NET HttpClient connection
    # pooling; every response path sends Content-Length, which 1.1 requires.
    protocol_version = "HTTP/1.1"

    def do_GET(self):
        if self.path == "/health":
            _send_json(self, 200, {"ok": True, "model_loaded": _MODEL is not None})
            return
        _drain_request_body(self)
        _send_json(self, 404, {"error": "not found"})

    def do_POST(self):
        if self.path == "/warmup":
            _drain_request_body(self)
            try:
                _load_model(
                    self.server.model_name,
                    self.server.device,
                    self.server.dtype,
                    self.server.attn_impl,
                )
                _send_json(self, 200, {"ok": True})
            except Exception as ex:
                self._send_error_500(ex)
            return

        if self.path != "/ocr":
            _drain_request_body(self)
            _send_json(self, 404, {"error": "not found"})
            return

        caller_output_dir = None
        save_results = False
        image_path = None
        owns_temp_output = False
        output_dir = None

        try:
            try:
                body = _read_json_body(self)
            except ValueError as ex:
                _send_json(self, 400, {"error": f"invalid JSON body: {ex}"})
                return

            if body is None:
                _send_json(self, 400, {"error": "empty body"})
                return

            image_base64 = body.get("image_base64")
            if not image_base64:
                _send_json(self, 400, {"error": "image_base64 is required"})
                return

            prompt = body.get("prompt") or "<image>\nFree OCR."
            caller_output_dir = body.get("output_dir")
            owns_temp_output = not bool(caller_output_dir)

            try:
                base_size = int(body.get("base_size", 1024))
                image_size = int(body.get("image_size", 768))
            except (TypeError, ValueError):
                _send_json(self, 400, {"error": "base_size and image_size must be integers"})
                return

            crop_mode = bool(body.get("crop_mode", True))
            save_results = bool(body.get("save_results", False))

            if caller_output_dir:
                output_dir = caller_output_dir
                os.makedirs(output_dir, exist_ok=True)
            else:
                output_dir = tempfile.mkdtemp(prefix="deepseek-ocr2-")

            try:
                image_bytes = base64.b64decode(image_base64)
            except ValueError as ex:
                _send_json(self, 400, {"error": f"invalid image_base64: {ex}"})
                return
            if not image_bytes:
                _send_json(self, 400, {"error": "image_base64 decoded to empty bytes"})
                return

            with tempfile.NamedTemporaryFile(suffix=_image_suffix(image_bytes), delete=False) as tmp:
                tmp.write(image_bytes)
                image_path = tmp.name

            # Upstream infer() only produces output (text or saved files) when
            # the '<image>' tag is part of the prompt; without it the call
            # returns None and nothing is written.
            if "<image>" not in prompt:
                prompt = "<image>\n" + prompt

            tokenizer, model = _load_model(
                self.server.model_name,
                self.server.device,
                self.server.dtype,
                self.server.attn_impl,
            )

            if _INFER_LOCK.locked():
                _progress("ocr queued (inference in progress)")
            with _INFER_LOCK:
                t0 = time.time()
                _progress("ocr start")
                heartbeat_stop = threading.Event()
                heartbeat = threading.Thread(
                    target=_infer_heartbeat, args=(heartbeat_stop, t0), daemon=True
                )
                heartbeat.start()
                try:
                    # eval_mode makes upstream infer() return the recognized text;
                    # its branch returns early, so with save_results the files would
                    # not be written. Saving results therefore runs the non-eval
                    # branch and the text is read back from result.mmd below.
                    res = model.infer(
                        tokenizer,
                        prompt=prompt,
                        image_file=image_path,
                        output_path=output_dir,
                        base_size=base_size,
                        image_size=image_size,
                        crop_mode=crop_mode,
                        save_results=save_results,
                        eval_mode=not save_results,
                    )
                finally:
                    heartbeat_stop.set()
                    heartbeat.join(timeout=2)
                elapsed_ms = int((time.time() - t0) * 1000)
                _progress(f"ocr done in {elapsed_ms / 1000:.1f}s")

            text = None
            if isinstance(res, str):
                text = res
            elif isinstance(res, dict):
                text = res.get("text") or res.get("result") or res.get("markdown")
            if text is None and save_results:
                mmd_path = os.path.join(output_dir, "result.mmd")
                if os.path.isfile(mmd_path):
                    with open(mmd_path, encoding="utf-8") as f:
                        text = f.read().strip()
            if text is None:
                text = ""

            files = []
            if save_results:
                for name in ["result.mmd", "result_ori.mmd", "result_with_boxes.jpg"]:
                    candidate = os.path.join(output_dir, name)
                    if os.path.isfile(candidate):
                        files.append(name)

            keep_outputs = not owns_temp_output or save_results
            _send_json(
                self,
                200,
                {
                    "text": text,
                    "output_dir": output_dir if keep_outputs else None,
                    "files": files if keep_outputs else [],
                    "elapsed_ms": elapsed_ms,
                },
            )
        except Exception as ex:
            self._send_error_500(ex)
        finally:
            if image_path is not None:
                try:
                    os.unlink(image_path)
                except OSError:
                    pass
            if owns_temp_output and not save_results and output_dir:
                shutil.rmtree(output_dir, ignore_errors=True)

    def _send_error_500(self, ex: Exception):
        tb = traceback.format_exc()
        if len(tb) > 6000:
            tb = tb[-6000:]
        try:
            _send_json(self, 500, {"error": str(ex), "traceback": tb})
        except OSError:
            pass

    def log_message(self, format, *args):
        return


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=8008)
    parser.add_argument("--model", default=os.getenv("DEEPSEEK_OCR2_MODEL", "deepseek-ai/DeepSeek-OCR-2"))
    parser.add_argument("--device", default=os.getenv("DEEPSEEK_OCR2_DEVICE", "cuda"))
    parser.add_argument("--dtype", default=os.getenv("DEEPSEEK_OCR2_DTYPE", "bfloat16"))
    parser.add_argument("--attn-impl", default=os.getenv("DEEPSEEK_OCR2_ATTN_IMPL", "flash_attention_2"))
    args = parser.parse_args()
    args.device = _canonical_device(args.device)

    server = ThreadingHTTPServer((args.host, args.port), _Handler)
    server.model_name = args.model
    server.device = args.device
    server.dtype = args.dtype
    server.attn_impl = args.attn_impl

    print(f"DeepSeek OCR2 server listening on {args.host}:{args.port}", flush=True)
    server.serve_forever()


if __name__ == "__main__":
    main()
