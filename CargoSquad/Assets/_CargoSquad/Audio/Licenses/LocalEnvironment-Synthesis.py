"""Rebuild only the three local environmental loops using periodic harmonic tones.
No noise, random samples, airflow, pump strokes or third-party recordings are used.
Usage: python3 LocalEnvironment-Synthesis.py <environment-audio-folder>
"""
import array
import hashlib
import json
import math
from pathlib import Path
import sys
import wave

RATE = 44100
TAU = 2 * math.pi

def write(folder, name, seconds, signal, rms_db):
    samples = [signal(i / RATE) for i in range(int(seconds * RATE))]
    mean = sum(samples) / len(samples)
    samples = [v - mean for v in samples]
    rms = math.sqrt(sum(v * v for v in samples) / len(samples))
    gain = 10 ** (rms_db / 20) / rms
    pcm = array.array('h', (round(v * gain * 32767) for v in samples))
    if sys.byteorder != 'little': pcm.byteswap()
    path = folder / name
    with wave.open(str(path), 'wb') as out:
        out.setnchannels(1); out.setsampwidth(2); out.setframerate(RATE); out.writeframes(pcm.tobytes())
    values = [v / 32768 for v in pcm]
    return dict(file=name, sha256=hashlib.sha256(path.read_bytes()).hexdigest(), duration_s=seconds,
                channels=1, sample_rate=RATE, rms_dbfs=20 * math.log10(math.sqrt(sum(v*v for v in values)/len(values))),
                peak_dbfs=20*math.log10(max(abs(v) for v in values)),
                seam_step=abs(values[0]-values[-1]), max_internal_step=max(abs(a-b) for a,b in zip(values,values[1:])),
                generator='LocalEnvironment-Synthesis.py', noise_layers=0)

def main():
    folder = Path(sys.argv[1]); folder.mkdir(parents=True, exist_ok=True)
    def rotor(t):
        pulse = .32 + .68 * ((1 + math.cos(TAU * 11 * t)) / 2) ** 2
        return pulse * (math.sin(TAU*110*t) + .35*math.sin(TAU*220*t) + .12*math.sin(TAU*330*t)) + .11*math.sin(TAU*55*t)
    reports = [write(folder, 'HelicopterRotorLoop.wav', 6, rotor, -24),
               write(folder, 'PowerHumLoop.wav', 8, lambda t: math.sin(TAU*100*t)+.2*math.sin(TAU*200*t)+.08*math.sin(TAU*300*t), -28),
               write(folder, 'ServiceMachineryLoop.wav', 8, lambda t: math.sin(TAU*120*t)+.18*math.sin(TAU*240*t)+.06*math.sin(TAU*360*t), -30)]
    print(json.dumps(reports, indent=2))

if __name__ == '__main__': main()
