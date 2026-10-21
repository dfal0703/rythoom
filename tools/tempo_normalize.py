"""곡의 템포를 곡 전체에서 일정하게 만든다 (AI 생성 곡은 시작이 느리고 끝이 처지는 등 템포가 흔들린다).

사용 예:
  python tools/tempo_normalize.py "음악/Relentless Rampage 175.wav" 음악/rampage175_norm.wav --bpm-guess 178

  1) 온셋 신호에서 동적계획법(DP)으로 박 시각을 추적하고,
  2) 앞뒤 20박 국소 2차 회귀로 매끄러운 박 시각 곡선을 만든 뒤,
  3) 모든 박이 일정한 간격(--bpm, 기본은 곡 중앙값)에 오도록 시간 축을 보정한다 — 음정은 그대로 두는
     WSOLA 시간 늘이기(변화율이 작아 소리 변형이 거의 없다).
  결과 파일은 첫 박(첫 DP 박)이 0초이고, 마디 첫 박 위치는 알 수 없으니 make_loop.py에서 4의 배수 박으로 자른다.

필요: numpy, soundfile.
"""
import argparse

import numpy as np
import soundfile as sf

HOP, WIN = 240, 1024  # 온셋 분석: 5ms 이동, 21ms 창 (48kHz)


def onset_envelope(mono: np.ndarray, sr: int):
    n = (len(mono) - WIN) // HOP
    frames = np.lib.stride_tricks.sliding_window_view(mono, WIN)[::HOP][:n] * np.hanning(WIN)
    lm = np.log1p(np.abs(np.fft.rfft(frames, axis=1)).astype(np.float32) * 10.0)
    flux = np.maximum(lm[1:] - lm[:-1], 0).sum(axis=1)
    flux = np.maximum(flux - np.convolve(flux, np.ones(81) / 81, mode="same"), 0)
    fps = sr / HOP
    local = np.convolve(flux, np.ones(int(fps * 2)) / int(fps * 2), mode="same") + 1e-3
    return flux, np.clip(flux / local, 0, 6), fps


def track_beats(flux, onset, fps, bpm_guess):
    t0 = fps * 60.0 / bpm_guess
    lo, hi = int(0.8 * t0), int(1.25 * t0)
    taus = np.arange(lo, hi + 1)
    penalty = 120.0 * np.log(taus / t0) ** 2
    n = len(onset)
    score = onset.copy()
    prev = np.full(n, -1, dtype=np.int64)
    for i in range(hi, n):
        cand = score[i - taus] - penalty
        k = int(np.argmax(cand))
        score[i] = onset[i] + cand[k]
        prev[i] = i - taus[k]
    tail = int(fps * 2)
    i = int(np.argmax(score[n - tail :])) + n - tail
    path = []
    while i >= 0:
        path.append(i)
        if prev[i] < 0:
            break
        i = int(prev[i])
    path = np.array(path[::-1])
    times = []
    for b in path:
        a, c, d = flux[max(b - 1, 0)], flux[b], flux[min(b + 1, n - 1)]
        den = a - 2 * c + d
        off = 0.5 * (a - d) / den if abs(den) > 1e-9 else 0.0
        times.append((b + 1 + float(np.clip(off, -1, 1))) / fps)
    return np.array(times)


def smooth_beats(t: np.ndarray, half: int = 20) -> np.ndarray:
    out = np.empty_like(t)
    k = np.arange(len(t), dtype=np.float64)
    for i in range(len(t)):
        a, b = max(0, i - half), min(len(t), i + half + 1)
        coef = np.polyfit(k[a:b] - i, t[a:b], 2)
        out[i] = coef[-1]
    return out


def resample_warp(x: np.ndarray, sr: int, src_seconds: np.ndarray) -> np.ndarray:
    """출력 샘플마다 원본의 src_seconds[i]초 위치 값을 창 sinc 보간(16탭)으로 읽는다.
    겹쳐 더하는 과정이 없어 소리가 깨지지 않는다. 대신 읽는 속도(1 ± 수 %)만큼 음정이 같이 변한다."""
    taps, phases = 16, 1024
    ks = np.arange(-7, 9)
    frac = np.arange(phases) / phases
    arg = ks[None, :] - frac[:, None]
    table = np.sinc(arg) * np.kaiser(taps + 1, 8.6)[:-1][None, :] ** 0 * np.i0(8.6 * np.sqrt(np.clip(1 - (arg / 8.0) ** 2, 0, 1))) / np.i0(8.6)
    table /= table.sum(axis=1, keepdims=True)
    table = table.astype(np.float32)
    pad = 32
    xp = np.pad(x, ((pad, pad), (0, 0)))
    out = np.empty((len(src_seconds), x.shape[1]), dtype=np.float32)
    step = 400_000
    for i0 in range(0, len(src_seconds), step):
        pos = src_seconds[i0 : i0 + step] * sr + pad
        idx = np.floor(pos).astype(np.int64)
        ph = np.minimum(((pos - idx) * phases + 0.5).astype(np.int64), phases - 1)
        gather = xp[idx[:, None] + ks[None, :]]  # (n, 16, ch)
        out[i0 : i0 + step] = np.einsum("nk,nkc->nc", table[ph], gather)
    return out


def wsola(x: np.ndarray, sr: int, sigma, out_len: int, frame: int = 2048, hop: int = 512, delta: int = 160,
          preemph: bool = False) -> np.ndarray:
    """출력 시각 -> 원본 시각 함수 sigma(초)를 따라가는 WSOLA. x는 (n, 2)."""
    pad = frame + delta + 8
    xp = np.pad(x, ((pad, pad + frame), (0, 0)))
    mono = xp.mean(axis=1).astype(np.float32)
    if preemph:
        mono = np.diff(mono, prepend=mono[:1]).astype(np.float32)  # 고음 위상 정렬을 더 중요하게 본다
    win = (0.5 - 0.5 * np.cos(2 * np.pi * np.arange(frame) / frame)).astype(np.float32)
    lead = frame  # 출력 시작 앞의 여유(첫 박 타격이 창 가장자리에서 줄어들지 않게)
    y = np.zeros((out_len + 2 * frame, 2), dtype=np.float32)
    weight = np.zeros(out_len + 2 * frame, dtype=np.float32)
    prev_start = None
    m = -(frame // hop)
    while m * hop < out_len:
        out_pos = m * hop
        target = int(round(sigma(out_pos / sr) * sr)) + pad
        if prev_start is None:
            start = target
        else:
            ideal = mono[prev_start + hop : prev_start + hop + frame]
            lo = target - delta
            seg = mono[lo : target + delta + frame]
            views = np.lib.stride_tricks.sliding_window_view(seg, frame)
            scores = views @ ideal
            norms = np.sqrt((views ** 2).sum(axis=1)) + 1e-6
            start = lo + int(np.argmax(scores / norms))
        chunk = xp[start : start + frame] * win[:, None]
        y[out_pos + lead : out_pos + lead + frame] += chunk
        weight[out_pos + lead : out_pos + lead + frame] += win
        prev_start = start
        m += 1
    weight = np.maximum(weight, 1e-3)
    return (y / weight[:, None])[lead : lead + out_len]


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--bpm-guess", type=float, required=True, help="대략의 BPM(±5%)")
    ap.add_argument("--bpm", type=float, default=0.0, help="목표 BPM (기본: 박 간격 중앙값)")
    ap.add_argument("--start-seconds", type=float, default=-1.0,
                    help="출력이 시작할 원본 시각(초). 기본은 첫 박 — 곡의 진짜 시작(무음 직후)부터 쓰려면 첫 소리 직전을 준다")
    ap.add_argument("--method", choices=["resample", "wsola"], default="resample",
                    help="resample: 음정이 보정량만큼 변하지만 소리가 깨지지 않는다(기본). wsola: 음정 유지, 잡음성 소리가 거칠어질 수 있다")
    ap.add_argument("--frame", type=int, default=2048)
    ap.add_argument("--hop", type=int, default=512)
    ap.add_argument("--delta", type=int, default=160)
    ap.add_argument("--preemph", action="store_true", help="매칭에 1차 차분(고음 강조)을 쓴다")
    args = ap.parse_args()

    x, sr = sf.read(args.src, dtype="float32", always_2d=True)
    flux, onset, fps = onset_envelope(x.mean(axis=1), sr)
    beats = track_beats(flux, onset, fps, args.bpm_guess)
    gaps = np.diff(beats)
    smooth = smooth_beats(beats)
    sgaps = np.diff(smooth)
    bpm_ref = args.bpm if args.bpm > 0 else 60.0 / float(np.median(sgaps))
    period = 60.0 / bpm_ref

    k = np.arange(len(smooth))
    tau_knots = k * period
    last_rate = sgaps[-1] / period
    first_rate = sgaps[0] / period

    def sigma(tau: float) -> float:
        if tau <= 0.0:
            return smooth[0] + tau * first_rate
        if tau >= tau_knots[-1]:
            return smooth[-1] + (tau - tau_knots[-1]) * last_rate
        return float(np.interp(tau, tau_knots, smooth))

    total = len(x) / sr
    end_tau = tau_knots[-1]
    while sigma(end_tau + 0.5) < total - 0.2:
        end_tau += 0.5
    tau_start = 0.0
    if args.start_seconds >= 0.0:
        tau_start = (args.start_seconds - smooth[0]) / first_rate  # 음수: 첫 박 앞의 도입부를 포함
    out_len = int((end_tau - tau_start) * sr)
    if args.method == "wsola":
        y = wsola(x, sr, lambda t: sigma(t + tau_start), out_len, args.frame, args.hop, args.delta, args.preemph)
    else:
        tau = tau_start + np.arange(out_len) / sr
        src = np.interp(tau, tau_knots, smooth)
        src = np.where(tau >= tau_knots[-1], smooth[-1] + (tau - tau_knots[-1]) * last_rate, src)
        src = np.where(tau <= 0.0, smooth[0] + tau * first_rate, src)
        y = resample_warp(x, sr, src)

    peak = float(np.abs(y).max())
    if peak > 0.999:
        y = y / peak * 0.999
    sf.write(args.dst, y, sr, subtype="PCM_16")

    rates = sgaps / period
    cents = 1200.0 * np.log2(rates)
    print("음정 변화(resample 사용 시, cents; +면 높아짐) 구간별 최대:")
    for a in range(0, int(smooth[-1]), 15):
        sel = (smooth[:-1] >= a) & (smooth[:-1] < a + 15)
        if sel.any():
            print(f"  {a:3d}-{a + 15:3d}s: {cents[sel].min():+6.1f} ~ {cents[sel].max():+6.1f}")
    print(f"박 {len(beats)}개 추적 (간격 이상치 {int((np.abs(gaps / np.median(gaps) - 1) > 0.12).sum())}개)")
    print(f"목표 BPM {bpm_ref:.4f} (주기 {period * 1000:.3f} ms) / 원곡 박 간격 변화율 {rates.min():.4f} ~ {rates.max():.4f}")
    print(f"시간 보정량(원본-목표) 최대 {np.abs(smooth - smooth[0] - tau_knots).max() * 1000:.0f} ms")
    print(f"출력 {args.dst}: {len(y) / sr:.3f}s, 박 격자 원점(첫 박) = 출력 {-tau_start * 1000:.1f} ms (원본 {smooth[0] * 1000:.1f} ms)")


if __name__ == "__main__":
    main()
