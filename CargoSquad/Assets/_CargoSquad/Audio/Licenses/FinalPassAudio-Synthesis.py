"""Cargo Squad final-pass audio builder (FinalPassAudio-Synthesis.py).

Original procedural sounds are synthesized from scratch (no input recordings) with a fixed
NumPy seed, so every run reproduces identical PCM. Kenney CC0 clips are only trimmed, layered,
faded and level-balanced. Usage:  python3 -I FinalPassAudio-Synthesis.py <decoded_kenney_wav_dir> <out_dir>  (Kenney OGGs decoded to mono 16-bit 44.1 kHz WAV with ffmpeg)
"""
import json
import sys
from pathlib import Path

import numpy as np
import wave

SR = 44100
RNG = np.random.default_rng(402_2026)


def db(x):
    return 20 * np.log10(max(x, 1e-12))


def periodic_noise(seconds, shape, channels=1, rng=None):
    """Noise that is exactly periodic over `seconds` (random-phase spectrum -> inverse FFT)."""
    rng = RNG if rng is None else rng
    n = int(round(seconds * SR))
    freqs = np.fft.rfftfreq(n, 1 / SR)
    out = []
    for _ in range(channels):
        mag = shape(np.maximum(freqs, 1e-3))
        mag[0] = 0
        phase = rng.uniform(0, 2 * np.pi, len(freqs))
        x = np.fft.irfft(mag * np.exp(1j * phase), n)
        out.append(x / np.max(np.abs(x)))
    return np.stack(out, axis=-1) if channels > 1 else out[0]


def smooth_lowpass(f, corner, order=2):
    return 1 / np.sqrt(1 + (f / corner) ** (2 * order))


def smooth_highpass(f, corner, order=2):
    return 1 / np.sqrt(1 + (corner / f) ** (2 * order))


def fft_filter(x, response):
    """Zero-phase Butterworth-magnitude filter applied in the frequency domain (padded, no wrap)."""
    n = len(x)
    pad = int(.25 * SR)
    m = n + 2 * pad
    spec = np.fft.rfft(np.concatenate([np.zeros(pad), x, np.zeros(pad)]))
    f = np.maximum(np.fft.rfftfreq(m, 1 / SR), 1e-3)
    return np.fft.irfft(spec * response(f), m)[pad:pad + n]


def bandpass(x, lo, hi, order=2):
    return fft_filter(x, lambda f: smooth_highpass(f, lo, order) * smooth_lowpass(f, hi, order))


def lowpass(x, hi, order=2):
    return fft_filter(x, lambda f: smooth_lowpass(f, hi, order))


def highpass(x, lo, order=2):
    return fft_filter(x, lambda f: smooth_highpass(f, lo, order))


class wavfile:
    @staticmethod
    def read(path):
        with wave.open(str(path), "rb") as w:
            sr, ch, width = w.getframerate(), w.getnchannels(), w.getsampwidth()
            raw = w.readframes(w.getnframes())
        assert width == 2, "expects 16-bit PCM"
        x = np.frombuffer(raw, dtype="<i2")
        return sr, (x.reshape(-1, ch) if ch > 1 else x)

    @staticmethod
    def write(path, sr, pcm):
        with wave.open(str(path), "wb") as w:
            w.setnchannels(1 if pcm.ndim == 1 else pcm.shape[1])
            w.setsampwidth(2)
            w.setframerate(sr)
            w.writeframes(pcm.astype("<i2").tobytes())


def fade(x, fade_in, fade_out):
    x = x.copy()
    a, b = int(fade_in * SR), int(fade_out * SR)
    if a:
        x[:a] *= np.linspace(0, 1, a) if x.ndim == 1 else np.linspace(0, 1, a)[:, None]
    if b:
        x[-b:] *= np.linspace(1, 0, b) if x.ndim == 1 else np.linspace(1, 0, b)[:, None]
    return x


def peak_to(x, peak_dbfs):
    x = x - np.mean(x, axis=0)
    return x * (10 ** (peak_dbfs / 20) / np.max(np.abs(x)))


def rms_to(x, rms_dbfs, peak_ceiling_dbfs):
    x = x - np.mean(x, axis=0)
    x = x * (10 ** (rms_dbfs / 20) / np.sqrt(np.mean(x ** 2)))
    ceiling = 10 ** (peak_ceiling_dbfs / 20)
    if np.max(np.abs(x)) > ceiling:
        x *= ceiling / np.max(np.abs(x))
    return x


def tone(freq_curve, amp_curve):
    phase = 2 * np.pi * np.cumsum(freq_curve) / SR
    return np.sin(phase) * amp_curve


def env_ad(n, attack, decay_tau):
    t = np.arange(n) / SR
    e = np.minimum(t / max(attack, 1e-4), 1) * np.exp(-np.maximum(t - attack, 0) / decay_tau)
    return e


def load(path):
    sr, x = wavfile.read(path)
    assert sr == SR
    return x.astype(np.float64) / 32768


def trim_lead(x, threshold_db=-50):
    idx = np.argmax(np.abs(x) > 10 ** (threshold_db / 20))
    return x[max(0, idx - int(.001 * SR)):]


# ---------------------------------------------------------------- loops (periodic, seamless)

def helicopter_loop():
    L = 6.0                     # every component completes integer cycles in 6 s
    n = int(L * SR)
    t = np.arange(n) / SR
    bpf = 66 / L                # 11.0 Hz main-rotor blade passes
    phase = (t * bpf) % 1.0
    slap = np.exp(-((phase - .08) / .075) ** 2) + .55 * np.exp(-((phase - .58) / .09) ** 2)
    chop_noise = periodic_noise(L, lambda f: smooth_highpass(f, 90) * smooth_lowpass(f, 1000, 2) / f ** .25)
    chop = chop_noise * (.28 + .9 * slap)
    # Low "whup" body: harmonics of the blade rate below ~110 Hz, phase-locked to the slaps.
    body = sum((1 / k) * np.cos(2 * np.pi * k * bpf * t - .9 * k) for k in range(1, 10))
    body = body / np.max(np.abs(body)) * (.6 + .4 * slap)
    rumble = periodic_noise(L, lambda f: smooth_highpass(f, 25) * smooth_lowpass(f, 140, 3) / f ** .8)
    # Turbine: soft, low-level 430/860 Hz pair with gentle periodic drift; deliberately no bright whine.
    drift = 1 + .004 * np.sin(2 * np.pi * (2 / L) * t)
    turbine = .55 * tone(430 * drift, np.ones(n)) + .18 * tone(860 * drift, np.ones(n))
    # Tail rotor: faint buzz from noise amplitude-modulated at 57 Hz (integer cycles).
    tail_rate = 342 / L
    tail = periodic_noise(L, lambda f: smooth_highpass(f, 250) * smooth_lowpass(f, 1400, 2)) * \
        (.5 + .5 * np.cos(2 * np.pi * tail_rate * t)) ** 2
    mix = 1.0 * chop + .5 * body + .3 * rumble + .05 * turbine + .07 * tail
    return rms_to(mix, -19, -6), L


def industrial_bed_v1():
    """Retired first-pass bed (broadband 35-900 Hz noise). Manual review heard it as static, so it is no longer written.
    main() still synthesises it, so the shared RNG stream, and every clip generated after it, stays byte-identical."""
    L = 16.0
    n = int(L * SR)
    t = np.arange(n) / SR
    # Distant yard air: between pink and brown, rolled off above ~900 Hz so it never masks cues.
    air = periodic_noise(L, lambda f: smooth_highpass(f, 35, 2) * smooth_lowpass(f, 900, 2) / f ** .75, 2)
    # Very slow swells (periods of 16 s and 5.33 s) with different phases per channel.
    swell_l = 1 + .18 * np.sin(2 * np.pi * t / L) + .07 * np.sin(2 * np.pi * 3 * t / L + 1.1)
    swell_r = 1 + .18 * np.sin(2 * np.pi * t / L + 2.0) + .07 * np.sin(2 * np.pi * 3 * t / L + 2.6)
    air[:, 0] *= swell_l
    air[:, 1] *= swell_r
    # Far-off plant drone, well below the air, shared by both channels.
    drone = periodic_noise(L, lambda f: np.exp(-((f - 85) / 22) ** 2) + .5 * np.exp(-((f - 170) / 30) ** 2))
    mix = air + .35 * drone[:, None]
    return rms_to(mix, -28, -15), L


def industrial_bed():
    """Clean outdoor industrial atmosphere (replaces the static-like v1 bed): a soft distant plant drone and a very low
    rumble, with nothing above ~400 Hz, so there is no hiss or static. Every tone completes whole cycles in 16 s and the
    rumble is FFT-periodic, so the loop is seamless. It has its own RNG, so it never shifts the other clips' stream."""
    L = 16.0
    n = int(L * SR)
    t = np.arange(n) / SR
    rng = np.random.default_rng(402_2026_16)
    # Distant plant drone: 55 Hz with gentle 1/16 Hz and 3/16 Hz beating partners, plus soft second/third harmonics.
    def drone(offset):
        base = np.sin(2 * np.pi * 55 * t + offset) + .55 * np.sin(2 * np.pi * (55 + 1 / L) * t + 1.7 + offset)
        upper = .32 * np.sin(2 * np.pi * 110 * t + .4 + offset) + .18 * np.sin(2 * np.pi * (110 + 3 / L) * t + 2.2 + offset)
        third = .07 * np.sin(2 * np.pi * 165 * t + 1.1 + offset)
        return base + upper + third
    # Very low outdoor rumble, steeply rolled off above 160 Hz (4th order) so it reads as distance, not hiss.
    rumble = periodic_noise(L, lambda f: smooth_highpass(f, 28, 2) * smooth_lowpass(f, 160, 4) / f ** .5, 2, rng)
    swell_l = 1 + .12 * np.sin(2 * np.pi * t / L) + .05 * np.sin(2 * np.pi * 2 * t / L + 1.3)
    swell_r = 1 + .12 * np.sin(2 * np.pi * t / L + 2.1) + .05 * np.sin(2 * np.pi * 2 * t / L + .4)
    left = (.55 * drone(0) / 2.12 + .6 * rumble[:, 0]) * swell_l
    right = (.55 * drone(.6) / 2.12 + .6 * rumble[:, 1]) * swell_r
    return rms_to(np.stack([left, right], axis=-1), -30, -16), L


def power_hum():
    L = 8.0
    n = int(L * SR)
    t = np.arange(n) / SR
    harmonics = {100: 1.0, 150: .25, 200: .6, 300: .32, 400: .14, 500: .06}
    hum = sum(a * np.sin(2 * np.pi * f * t + i) for i, (f, a) in enumerate(harmonics.items()))
    hum = np.tanh(1.4 * hum / np.max(np.abs(hum)))          # transformer-like soft saturation
    flutter = 1 + .06 * np.sin(2 * np.pi * (3 / L) * t) + .03 * np.sin(2 * np.pi * (7 / L) * t)
    fan = periodic_noise(L, lambda f: smooth_highpass(f, 80) * smooth_lowpass(f, 700, 2) / f ** .5)
    mix = .8 * hum * flutter + .28 * fan
    return rms_to(mix, -20, -8), L


def service_machinery():
    L = 8.0
    n = int(L * SR)
    t = np.arange(n) / SR
    rumble = periodic_noise(L, lambda f: smooth_highpass(f, 30) * smooth_lowpass(f, 220, 3) / f ** .6)
    pump_rate = 12 / L       # 1.5 Hz pump stroke
    stroke = (t * pump_rate) % 1.0
    # Smooth 25 ms attacks keep each pump stroke soft (an instant attack would click every stroke).
    second = (stroke - .5) % 1.0
    chug = np.minimum(stroke / .04, 1) ** 2 * np.exp(-stroke / .12) + \
        .4 * np.minimum(second / .04, 1) ** 2 * np.exp(-second / .1)
    chug = chug * (1 - np.clip((stroke - .97) / .03, 0, 1)) + np.clip((stroke - .97) / .03, 0, 1) * 0
    chug_noise = periodic_noise(L, lambda f: smooth_highpass(f, 60) * smooth_lowpass(f, 420, 2))
    air = periodic_noise(L, lambda f: smooth_highpass(f, 300) * smooth_lowpass(f, 1500, 2) / f ** .3)
    motor = .4 * np.sin(2 * np.pi * 75 * t) + .2 * np.sin(2 * np.pi * 150 * t)
    mix = .7 * rumble + .55 * chug_noise * chug + .12 * air + .25 * motor
    return rms_to(mix, -21, -8), L


# ---------------------------------------------------------------- one-shots

def heavy_bash_whoosh():
    d = .46
    n = int(d * SR)
    t = np.arange(n) / SR
    noise = RNG.standard_normal(n)
    centre = 260 + 900 * np.exp(-((t - .15) / .1) ** 2)
    out = np.zeros(n)
    # Time-varying band-pass approximated by overlapping short windows.
    hop, win = 256, 1024
    window = np.hanning(win)
    padded = np.concatenate([noise, np.zeros(win)])
    for start in range(0, n, hop):
        c = centre[min(start, n - 1)]
        seg = padded[start:start + win] * window
        spec = np.fft.rfft(seg)
        f = np.fft.rfftfreq(win, 1 / SR)
        spec *= np.exp(-((np.log(np.maximum(f, 1) / c)) / .5) ** 2)
        out[start:start + win] += np.fft.irfft(spec, win)[:max(0, min(win, n - start))] if start + win <= n else \
            np.fft.irfft(spec, win)[:n - start]
    envelope = np.minimum(t / .06, 1) * np.exp(-np.maximum(t - .1, 0) / .12)
    out = lowpass(out * envelope, 2200)
    return peak_to(fade(out, .002, .04), -13)


def medic_second_wind():
    d = .95
    n = int(d * SR)
    t = np.arange(n) / SR
    sweep = 320 * (2.6 ** np.minimum(t / .55, 1))
    amp = np.minimum(t / .05, 1) * np.where(t < .55, 1, np.exp(-(t - .55) / .18))
    body = tone(sweep, amp) + .35 * tone(sweep * 2.005, amp) + .15 * tone(sweep * 3.01, amp)
    # Soft electrical crackle in the rising half only, echoing the approved Medic energy timbre.
    crackle = np.zeros(n)
    for start in RNG.uniform(.04, .5, 14):
        i = int(start * SR)
        m = int(.012 * SR)
        crackle[i:i + m] += RNG.standard_normal(m) * np.hanning(m) * RNG.uniform(.3, 1)
    crackle = bandpass(crackle, 1500, 5000)
    shimmer = tone(np.full(n, 830.6), np.exp(-np.maximum(t - .5, 0) / .2) * (t > .5) * .5)
    mix = .7 * body + .35 * crackle / max(1e-9, np.max(np.abs(crackle))) + .4 * shimmer
    return peak_to(fade(lowpass(mix, 6000), .003, .08), -12)


def scout_recon_scan():
    d = 1.1
    n = int(d * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for delay, gain in ((0, 1), (.24, .38), (.48, .14)):
        i = int(delay * SR)
        m = n - i
        tt = t[:m]
        f = 980 * (1 - .04 * np.minimum(tt / .3, 1))
        out[i:] += gain * tone(f, env_ad(m, .004, .16)) + gain * .25 * tone(f * 1.5, env_ad(m, .004, .09))
    whump = tone(np.full(n, 110.0), env_ad(n, .01, .09)) * .5
    return peak_to(fade(out + whump, .001, .1), -14)


def navy_overdrive():
    d = .72
    n = int(d * SR)
    t = np.arange(n) / SR
    clicks = np.zeros(n)
    for start, g in ((0, 1), (.46, .8)):
        i = int(start * SR)
        m = int(.03 * SR)
        clicks[i:i + m] += g * RNG.standard_normal(m) * np.exp(-np.arange(m) / (.004 * SR))
    clicks = bandpass(clicks, 900, 4500)
    sweep = 180 * (3 ** np.minimum(t / .45, 1))
    amp = np.minimum(t / .03, 1) * np.where(t < .45, 1, np.exp(-(t - .45) / .1))
    buzz = np.tanh(2.5 * tone(sweep, amp)) + .3 * tone(sweep * 2, amp)
    mix = .6 * clicks / np.max(np.abs(clicks)) + .5 * lowpass(buzz, 2500)
    return peak_to(fade(mix, .001, .06), -12)


# ---------------------------------------------------------------- Kenney-derived one-shots

def kenney_hurt(src):
    x = trim_lead(load(src / "impactPunch_medium_001.wav"))
    return peak_to(fade(x, .001, .03), -12)


def kenney_death(src):
    punch = trim_lead(load(src / "impactPunch_heavy_000.wav"))
    fall = trim_lead(load(src / "impactSoft_heavy_001.wav"))
    offset = int(.16 * SR)
    n = max(len(punch), offset + len(fall))
    out = np.zeros(n)
    out[:len(punch)] += punch
    out[offset:offset + len(fall)] += .8 * fall
    return peak_to(fade(lowpass(out, 7000), .001, .06), -11)


def kenney_bash_impact(src):
    x = trim_lead(load(src / "impactPunch_heavy_003.wav"))
    return peak_to(fade(x, .001, .03), -11)


# ---------------------------------------------------------------- writing + analysis

def write(out_dir, name, x):
    path = out_dir / name
    pcm = np.clip(np.round(x * 32767), -32768, 32767).astype(np.int16)
    wavfile.write(path, SR, pcm)
    return path


def analyse(path, loop=False):
    sr, pcm = wavfile.read(path)
    x = pcm.astype(np.float64) / 32768
    mono = x if x.ndim == 1 else x.mean(axis=1)
    above = np.flatnonzero(np.abs(mono) > 10 ** (-60 / 20))
    report = {
        "file": path.name, "sample_rate": sr, "channels": 1 if x.ndim == 1 else x.shape[1],
        "duration_s": round(len(x) / sr, 4), "peak_dbfs": round(db(np.max(np.abs(x))), 2),
        "rms_dbfs": round(db(np.sqrt(np.mean(x ** 2))), 2), "dc_offset": float(np.round(np.mean(x), 6)),
        "clipped_samples": int(np.sum(np.abs(pcm.astype(np.int32)) >= 32767)),
        "leading_silence_s": round(above[0] / sr, 4) if len(above) else None,
        "trailing_silence_s": round((len(mono) - 1 - above[-1]) / sr, 4) if len(above) else None,
    }
    if loop:
        # Seam jump compared with the typical sample-to-sample step inside the loop.
        steps = np.abs(np.diff(x, axis=0))
        seam = np.abs(x[0] - x[-1])
        report["loop_seam_step"] = float(np.round(np.max(seam), 6))
        report["loop_median_step"] = float(np.round(np.median(steps), 6))
        report["loop_p999_step"] = float(np.round(np.quantile(steps, .999), 6))
        report["loop_max_internal_step"] = float(np.round(np.max(steps), 6))
        report["loop_seamless"] = bool(np.max(seam) <= np.max(steps))
    return report


def main():
    src, out = Path(sys.argv[1]), Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    reports = []
    loops = {"HelicopterRotorLoop.wav": helicopter_loop()}
    industrial_bed_v1()  # retired, not written: keeps the shared RNG stream identical for the clips below
    loops.update({
        "IndustrialAmbienceLoop.wav": industrial_bed(),
        "PowerHumLoop.wav": power_hum(),
        "ServiceMachineryLoop.wav": service_machinery(),
    })
    for name, (x, _) in loops.items():
        reports.append(analyse(write(out, name, x), loop=True))
    for name, x in {
        "HeavyBashWhoosh.wav": heavy_bash_whoosh(),
        "MedicSecondWind.wav": medic_second_wind(),
        "ScoutReconScan.wav": scout_recon_scan(),
        "NavyOverdrive.wav": navy_overdrive(),
        "SurvivorHurt.wav": kenney_hurt(src),
        "SurvivorDeath.wav": kenney_death(src),
        "HeavyBashImpact.wav": kenney_bash_impact(src),
    }.items():
        reports.append(analyse(write(out, name, x)))
    print(json.dumps(reports, indent=1))
    (out / "analysis.json").write_text(json.dumps(reports, indent=1))


if __name__ == "__main__":
    main()
