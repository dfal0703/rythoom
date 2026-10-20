"""사운드 환경 검증용 합성 테스트 트랙 생성 (48kHz / 16bit / 모노, 50 BPM, 4마디).

사용: python tools/gen_test_tracks.py audio/test

- test_click_50bpm.wav : 박마다 짧은 클릭, 마디 첫 박만 높은 음 — 박 위치 확인용
- test_burst_50bpm.wav : 박마다 60ms 톤 버스트(첫 박 1500Hz, 나머지 1000Hz) — 시간 늘이기/필터/
                         루프백 녹음 분석처럼 신호가 뚜렷해야 하는 검증용
- test_loop_50bpm.wav  : 킥/스네어/하이햇/베이스 — 귀로 FX를 들어볼 때
"""
import sys
import wave
from pathlib import Path

import numpy as np

SR = 48000
BPM = 50.0
BEATS_PER_BAR = 4
BARS = 4
SPB = 60.0 / BPM
TOTAL = int(SR * SPB * BEATS_PER_BAR * BARS)


def write_wav(path: Path, mono: np.ndarray) -> None:
    peak = np.max(np.abs(mono))
    if peak > 0.98:
        mono = mono / peak * 0.98
    pcm = (mono * 32767).astype("<i2")
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


def env(n: int, decay: float) -> np.ndarray:
    return np.exp(-np.arange(n) / (SR * decay))


def place(buf: np.ndarray, start_sec: float, sig: np.ndarray) -> None:
    i = int(round(start_sec * SR))
    j = min(i + len(sig), len(buf))
    if i < len(buf):
        buf[i:j] += sig[: j - i]


def click(freq: float) -> np.ndarray:
    n = int(SR * 0.02)
    t = np.arange(n) / SR
    return np.sin(2 * np.pi * freq * t) * env(n, 0.004) * 0.9


def burst(freq: float, dur: float = 0.06, amp: float = 0.3, ramp: float = 0.003) -> np.ndarray:
    n = int(SR * dur)
    t = np.arange(n) / SR
    shape = np.ones(n)
    r = int(SR * ramp)
    shape[:r] = 0.5 - 0.5 * np.cos(np.pi * np.arange(r) / r)
    shape[-r:] = shape[:r][::-1]
    return np.sin(2 * np.pi * freq * t) * shape * amp


def kick() -> np.ndarray:
    n = int(SR * 0.35)
    t = np.arange(n) / SR
    freq = 50 + 110 * np.exp(-t * 28)
    phase = 2 * np.pi * np.cumsum(freq) / SR
    return np.sin(phase) * env(n, 0.12) * 0.95


def snare(rng: np.random.Generator) -> np.ndarray:
    n = int(SR * 0.25)
    t = np.arange(n) / SR
    noise = rng.uniform(-1, 1, n) * env(n, 0.07)
    tone = np.sin(2 * np.pi * 190 * t) * env(n, 0.05)
    return (noise * 0.6 + tone * 0.4) * 0.8


def hat(rng: np.random.Generator) -> np.ndarray:
    n = int(SR * 0.06)
    noise = rng.uniform(-1, 1, n)
    hp = np.diff(noise, prepend=0.0)
    return hp * env(n, 0.015) * 0.35


def bass(freq: float, dur: float) -> np.ndarray:
    n = int(SR * dur)
    t = np.arange(n) / SR
    saw = 2 * ((t * freq) % 1.0) - 1
    sub = np.sin(2 * np.pi * freq * t)
    fade = np.minimum(1.0, np.arange(n) / (SR * 0.01)) * env(n, dur * 0.6)
    return (saw * 0.25 + sub * 0.6) * fade * 0.7


def main(out_dir: Path) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    rng = np.random.default_rng(7)

    clk = np.zeros(TOTAL)
    brs = np.zeros(TOTAL)
    for b in range(BARS * BEATS_PER_BAR):
        downbeat = b % BEATS_PER_BAR == 0
        place(clk, b * SPB, click(1760.0 if downbeat else 880.0))
        place(brs, b * SPB, burst(1500.0 if downbeat else 1000.0))
    write_wav(out_dir / "test_click_50bpm.wav", clk)
    write_wav(out_dir / "test_burst_50bpm.wav", brs)

    mix = np.zeros(TOTAL)
    roots = [55.0, 55.0, 65.41, 49.0]
    for bar in range(BARS):
        t0 = bar * BEATS_PER_BAR * SPB
        for beat in range(BEATS_PER_BAR):
            tb = t0 + beat * SPB
            if beat in (0, 2):
                place(mix, tb, kick())
            if beat in (1, 3):
                place(mix, tb, snare(rng))
            place(mix, tb, hat(rng))
            place(mix, tb + SPB / 2, hat(rng) * 0.7)
        root = roots[bar % len(roots)]
        place(mix, t0, bass(root, SPB * 2 - 0.05))
        place(mix, t0 + SPB * 2, bass(root * 1.5, SPB * 2 - 0.05))
    write_wav(out_dir / "test_loop_50bpm.wav", mix)

    print(f"wrote 3 files to {out_dir} / {BPM} BPM, {BARS} bars, {TOTAL / SR:.1f}s, {SR}Hz mono 16bit")


if __name__ == "__main__":
    main(Path(sys.argv[1]))
