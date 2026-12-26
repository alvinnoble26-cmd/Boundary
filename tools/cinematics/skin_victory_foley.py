"""Rebuild the three original, synchronized victory sound effects. Python stdlib only."""
import array
import math
from pathlib import Path
import random
import sys
import wave

RATE = 44100
TAU = math.tau
OUT = Path(__file__).resolve().parents[2] / 'Assets/Game/Resources/Boundary'


class Take:
    def __init__(self, seconds, seed):
        self.samples = [0.] * (round(RATE * seconds) * 2)
        self.rng = random.Random(seed)

    def sound(self, when, duration, gain, start, end, *, attack=.03, decay=1.6,
              hiss=0., edge=0., flutter=0., rate=0., pan=0., sweep=0., rough=0.):
        """Damped chirp with a sweeping filtered noise component and irregular pitch."""
        first = round(when * RATE)
        count = round(duration * RATE)
        phase = filt = drift = 0.
        side = self.rng.random() * TAU
        ratio = math.log(end / start)
        for k in range(min(count, len(self.samples)//2 - first)):
            u = k / count
            noise = self.rng.uniform(-1, 1)
            drift += (noise - drift) * .015
            freq = start * math.exp(ratio * u)
            filt += (noise - filt) * min(.98, TAU*freq/RATE)
            trill = math.sin(TAU*rate*k/RATE + side)
            phase += TAU * freq / RATE * (1 + .13*flutter*trill + rough*drift)
            amp = gain * min(1, u / attack) * (1-u)**decay
            amp *= 1 - flutter * .5 * (1 - trill)
            color = math.sin(phase + edge*math.sin(phase*2.02)) * (1-hiss) + 1.95*hiss*filt
            p = max(-.95, min(.95, pan + sweep*u))
            i = (first+k)*2
            self.samples[i] += amp * color * math.sqrt(1-p)
            self.samples[i+1] += amp * color * math.sqrt(1+p)

    def bubbles(self, at, count, span, level):
        for index in range(count):
            tone = self.rng.uniform(430, 1250)
            self.sound(at+index*span/count, .115, level, tone, tone*2.15,
                       edge=.18, attack=.055, decay=3., pan=self.rng.uniform(-.65,.65))

    def paper(self, at, seconds, amp, pan, sweep):
        self.sound(at,seconds,amp,6800,830,attack=.11,hiss=1.,pan=pan,sweep=sweep)
        for i in range(round(seconds*78)):
            self.sound(at+self.rng.uniform(0,seconds*.86), self.rng.uniform(.012,.047),
                       self.rng.uniform(.02,.13)*amp*5, 10300,1750,attack=.02,hiss=.87,
                       pan=self.rng.uniform(-.63,.63))

    def save(self, name):
        # Sparse early reflections leave the comic pause and the paper transients clear.
        mix = self.samples[:]
        for lag, amount in ((.031,.15),(.057,-.11),(.111,.084),(.183,.057),(.238,.044)):
            delay = 2*round(RATE*lag)
            for i in range(delay,len(mix)):
                mix[i] += amount*self.samples[(i-delay)^1]
        audio = array.array('h', (round(28900 * math.tanh(x*1.62)) for x in mix))
        if sys.byteorder != 'little':
            audio.byteswap()
        with wave.open(str(OUT / ('Victory'+name+'.wav')), 'wb') as target:
            target.setparams((2,2,RATE,0,'NONE','not compressed'))
            target.writeframes(audio.tobytes())


def big_burp():
    t = Take(6.2, 101)
    t.bubbles(.08, 3, .37, .16)
    t.sound(.35,.33,.18,690,1630,flutter=.38,rate=14,edge=.30,pan=-.27)
    t.sound(.77,1.25,.38,360,5500,attack=.87,hiss=.95,pan=.63,sweep=-.94)
    t.sound(.75,1.25,.24,94,475,attack=.84,flutter=.53,rate=12,edge=.37)
    t.bubbles(1.10, 7, .79, .099)
    t.sound(1.89,.38,.49,285,51,edge=.42,rough=.6,decay=2.5)
    t.sound(2.02,.76,.24,163,750,attack=.36,edge=.56,rate=22,flutter=.6)
    t.sound(2.31,.49,.15,480,2430,attack=.60,edge=.34)
    # After the held silence, a sputtering pitched resonator and three descending formants.
    for freq, amp, edge in ((119,.54,.82),(260,.23,.52),(510,.13,.65),(1030,.055,.35)):
        t.sound(3.29,.98,amp,freq,freq*.36,attack=.015,decay=1.06,rate=29,flutter=.7,
                edge=edge,hiss=.22,rough=1.44)
    t.sound(3.32,1.93,.63,96,27,edge=.21,rough=.21)
    t.sound(3.33,1.72,.43,3400,70,hiss=.93,pan=-.4,sweep=.88)
    t.sound(3.6,1.20,.28,170,2150,attack=.72,hiss=.97,pan=.5,sweep=-1)
    t.sound(4.69,.44,.46,140,42,edge=.65)
    t.sound(5.14,.19,.108,1040,520,edge=.31,pan=-.22)
    t.sound(5.63,.28,.21,450,1720,edge=.08,pan=.28)
    t.save('Burponaut')


def last_page():
    t = Take(6.0, 102)
    for i in range(6):
        t.paper(.13+i*.083,.08,.072,-.55,.12)
    t.sound(.58,.48,.38,490,6800,attack=.24,hiss=.94,pan=-.84,sweep=1.68)
    t.sound(.63,.68,.37,305,53,edge=.12,pan=-.61,sweep=1.17)
    t.paper(.85,.72,.098,-.64,1.3)
    for i in range(5):
        t.paper(1.32+i*.126,.10,.085,.54,-.24)
    t.sound(1.97,.37,.22,75,183,attack=.88,edge=.35)
    t.paper(2.23,.69,.29,-.85,1.7)
    t.sound(2.24,.79,.48,166,38,edge=.57,flutter=.36,rate=37)
    for at, pan in ((2.98,-.53),(3.31,.56),(3.56,-.12)):
        t.paper(at,.24,.23,pan,-.56*pan)
        t.sound(at+.05,.2,.17,291,94,edge=.54,decay=3)
    t.sound(3.85,1.77,.37,1210,73,attack=.39,hiss=.91,pan=-.72,sweep=1.52)
    t.sound(4.11,1.59,.18,1060,248,attack=.24,flutter=.23,rate=9,pan=-.48,sweep=1.16)
    t.paper(4.54,.28,.13,.41,.35)
    t.save('Flipshred')


def last_eclipse():
    t = Take(6.6, 103)
    t.sound(.01,3.0,.26,63,189,attack=.55,edge=.23,flutter=.35,rate=6)
    t.sound(.03,2.55,.20,390,2200,attack=.79,hiss=.94,pan=.35,sweep=-.7)
    for at, pan in ((.38,-.5),(.81,.5),(1.18,-.4),(1.49,.35)):
        t.sound(at,.48,.29,2810,190,attack=.22,hiss=.92,pan=pan,sweep=-pan*.9)
    # Metallic wing hinges and a heavy closing shutter.
    for i in range(18):
        freq = t.rng.uniform(1210,5940)
        t.sound(1.2+i*.057,.36,.045,freq,freq*.90,pan=t.rng.uniform(-.72,.72))
    t.sound(2.15,.93,.48,205,39,edge=.18)
    t.sound(2.28,.59,.24,8650,290,hiss=.91)
    for at, pan in ((2.82,-.67),(3.01,.68),(3.27,-.38),(3.39,.37)):
        t.sound(at,.27,.38,10700,270,edge=.6,hiss=.81,pan=pan)
        t.sound(at,.80,.22,146,37,edge=.42,rough=1.82,pan=pan)
    t.sound(3.56,2.64,.55,75,28,edge=.33)
    t.sound(3.57,2.78,.29,2270,116,attack=.24,hiss=.98)
    for i in range(28):
        freq = t.rng.uniform(1700,5800)
        t.sound(t.rng.uniform(3.66,5.6),.86,.025,freq,freq*.97,attack=.05,pan=t.rng.uniform(-.83,.83))
    t.sound(4.26,2.21,.25,144,49,attack=.15,edge=.04,flutter=.26,rate=10)
    t.save('Solmolt')


if __name__ == '__main__':
    big_burp()
    last_page()
    last_eclipse()
