"""곡(wav)에서 박 격자에 맞춰 루프용 wav를 잘라 만든다.

사용 예 (Relentless Rampage 기준):
  python tools/make_loop.py "음악/Relentless Rampage.wav" audio/music/shotgun_theme.wav \
      --bpm 141.195 --first-beat 0.144 --start-beat 228 --bars 32 --crossfade-beats 2

- --first-beat : 곡에서 첫 박(첫 타격)의 시각(초).
- --start-beat : 루프를 시작할 박 번호(첫 박이 0). 4의 배수면 첫 박과 같은 마디 위치다.
- --bars       : 루프 길이(마디, 4/4 가정). 파일 길이는 정확히 bars*4 박이 되도록 샘플을 반올림해 맞춘다.
- --crossfade-beats : 루프 끝을 "시작 직전의 소리"와 등가 파워로 섞는 길이(박). 시작 타격은 건드리지 않고,
  되감기는 지점에서 파형이 시작 직전 소리에서 시작 소리로 그대로 이어진다.
- --intro      : 루프 앞의 곡 처음(첫 박부터)을 파일에 포함한다. 곡이 처음부터 한 번 재생되고, 이후
  루프 구간만 반복한다. 이때 출력되는 LoopStartSeconds를 MusicTrackResource에 적는다.

필요: numpy, soundfile.
"""
import argparse

import numpy as np
import soundfile as sf


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--bpm", type=float, required=True)
    ap.add_argument("--first-beat", type=float, required=True)
    ap.add_argument("--start-beat", type=int, required=True)
    ap.add_argument("--bars", type=int, required=True)
    ap.add_argument("--crossfade-beats", type=float, default=2.0)
    ap.add_argument("--intro", action="store_true")
    args = ap.parse_args()

    x, sr = sf.read(args.src, dtype="float32", always_2d=True)
    beat = 60.0 / args.bpm
    a = int(round((args.first_beat + args.start_beat * beat) * sr))
    length = int(round(args.bars * 4 * beat * sr))
    xf = int(round(args.crossfade_beats * beat * sr))
    b = a + length

    if a - xf < 0 or b > len(x):
        raise SystemExit(f"범위를 벗어났습니다: 시작 {a / sr:.3f}s, 끝 {b / sr:.3f}s, 곡 길이 {len(x) / sr:.3f}s")

    begin = int(round(args.first_beat * sr)) if args.intro else a
    out = x[begin:b].copy()
    if xf > 0:
        theta = np.linspace(0.0, np.pi / 2.0, xf, dtype=np.float32)[:, None]
        tail = x[b - xf : b]
        pre_head = x[a - xf : a]
        out[len(out) - xf :] = tail * np.cos(theta) + pre_head * np.sin(theta)

    sf.write(args.dst, out, sr, subtype="PCM_16")
    print(f"{args.dst}: {sr} Hz, {len(out)} 프레임 = {len(out) / sr:.4f}s "
          f"(원곡 {begin / sr:.3f}s ~ {b / sr:.3f}s, 루프 {args.bars}마디, 크로스페이드 {xf / sr * 1000:.0f}ms)")
    print(f"LoopStartSeconds = {(a - begin) / sr:.6f}  ({a - begin} 프레임)")


if __name__ == "__main__":
    main()
