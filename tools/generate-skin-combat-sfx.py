"""Render the twelve original one-shot skin accents as mono PCM, without samples."""
import array
import math
from pathlib import Path
import random
import sys
import wave

OUT = Path(__file__).resolve().parents[1] / 'Assets/Game/Resources/Boundary/SolarBlaster'
RATE = 32000
TAU = math.tau


class Cue:
    def __init__(self, duration, seed):
        self.data = [0.] * round(duration * RATE)
        self.rng = random.Random(seed)

    def sweep(self, start, duration, hz, end, gain, friction=0., flutter=0., attack=.009, tail=2.):
        """Damped resonator or noisy membrane. Integrate frequency to keep sweeps continuous."""
        phase = lp = 0.
        offset = round(start*RATE)
        for i in range(min(round(duration*RATE), len(self.data)-offset)):
            t = i/RATE
            f = t/duration
            pitch = hz * (end/hz)**f * (1+.052*math.sin(TAU*flutter*t))
            phase += pitch * TAU/RATE
            env = (1-math.exp(-t/attack)) * (1-f)**tail
            env *= (.78+.22*math.cos(TAU*flutter*t))
            # One-pole residual emphasises the transients of paper and wingbeats.
            n = self.rng.uniform(-1,1)
            lp += min(.82,TAU*pitch/RATE)*(n-lp)
            sound = math.sin(phase) + .17*math.sin(phase*2.018)
            self.data[offset+i] += ((1-friction)*sound + friction*(n-lp))*gain*env

    def save(self, name):
        peak = max(map(abs,self.data))
        audio = array.array('h',(round(math.tanh(1.23*x/peak)*28500) for x in self.data))
        if sys.byteorder == 'big':
            audio.byteswap()
        with wave.open(str(OUT / (name+'.wav')), 'wb') as f:
            f.setparams((1,2,RATE,0,'NONE','not compressed'))
            f.writeframes(audio.tobytes())
        print(name,round(len(self.data)/RATE,3),'seconds',max(map(abs,audio)),'peak')


def puffer(cue, seed):
    c = Cue(.46,seed)
    if cue == 'Load':
        c.sweep(0,.405,1200,3800,.48,1,9,.031,1.15)
        c.sweep(.018,.31,360,1310,.75,.04,21,.035,.64)
        pops = (.071,.206,.293)
    elif cue == 'Fire':
        c.sweep(0,.25,290,58,1.,.08,25,.001)
        c.sweep(.006,.205,839,222,.51,.12,38,.003)
        pops = (.006,.013,.09,.146)
    else:
        c.sweep(0,.38,1900,380,.37,1,16,.015)
        c.sweep(.014,.3,895,385,.44,.03,24,.014,1.18)
        pops = (0,.048,.077,.106,.197,.219,.286,.314)
    for at in pops:
        hz = c.rng.uniform(311,811)
        c.sweep(at,.093,hz,hz*2.85,.71,.015,0,.0016,2.7)
    c.save('burponaut'+cue)


def paper(cue, seed, duration, count):
    c = Cue(duration,seed)
    c.sweep(0,duration,690,4900,.62,1.,19,.022,1.65)
    # Fibres breaking in grouped clusters, bookended by a crease and a snap.
    for i in range(count):
        u = (i/count)**1.4
        t = u*duration*.77
        rate = c.rng.uniform(890,5900)
        c.sweep(t,.015+.037*u,rate,rate*.52,.4+.53*(1-u),.99,0,.0006,2)
        c.sweep(t,.023,rate*.42,rate*.38,.13,.46,0,.0005)
    if cue in ('Load','Grapple'):
        c.sweep(.007,.182,510,1180,.52,.31,45,.005)
        c.sweep(duration*.65,.095,630,123,.81,.4,0,.0016)
    else:
        c.sweep(.008,duration*.58,205,53,.93,.16,0,.004)
        c.sweep(.028,duration*.67,2400,850,.54,.63,16,.008)
    c.save('flipshred'+cue)


def moth(cue, seed, fall):
    c = Cue(.63,seed)
    c.sweep(0,.51,990,5000,.35,1,17,.042,1.2)
    c.sweep(0,.45,302 if fall else 71,62 if fall else 384,.65,.03,9,.013,1.48)
    # Inharmonic chitin clicks and glass refractions. No sampled recordings.
    for i, freq in enumerate((802,1477,2284,3920,5093)):
        onset = i*.014 if fall else .099-i*.018
        c.sweep(onset,.48,freq,freq*(.87 if fall else 1.08),.53/(1+.9*i),.02,13,.004,2.4)
    for i in range(6):
        c.sweep(.005+i*.062,.076,1700,3800,.32*(1-.109*i),.98,0,.008)
    c.save('solmolt'+cue)


if __name__ == '__main__':
    for index, action in enumerate(('Load','Fire','Dash')):
        puffer(action,index)
    for i, args in enumerate((('Load',.29,15),('Fire',.31,24),('Dash',.362,29),
                              ('Slice',.295,35),('Grapple',.47,38))):
        paper(args[0],15+i,*args[1:])
    for index, action in enumerate(('Load','Fire','Dash','Arrive')):
        moth(action,100+index,action in ('Fire','Dash'))
