# מוזיקה מקורית לסרטון 0.14: 116 BPM, רה מינור, פד "נושם" עם דחיסה לפי הקיק, פלאק מלודי ושבירה קצרה באמצע
import numpy as np, wave
SR=44100; BPM=116; BEAT=60/BPM; BAR=4*BEAT
BARS=29; TAIL=1.8
N=int((BARS*BAR+TAIL)*SR)
drums=np.zeros(N); music=np.zeros(N); rng=np.random.default_rng(11)
def add(buf,sig,t,g=1.0):
    i=int(t*SR); j=min(N,i+len(sig))
    if 0<=i<N: buf[i:j]+=sig[:j-i]*g
def env(n,a=0.003,d=0.2):
    t=np.arange(n)/SR; e=np.exp(-t/d); k=int(a*SR)
    if k>0: e[:k]*=np.linspace(0,1,k)
    return e
def kick():
    n=int(0.32*SR); t=np.arange(n)/SR; f=50+120*np.exp(-t/0.03); ph=2*np.pi*np.cumsum(f)/SR
    return np.sin(ph)*np.exp(-t/0.14)
def noise(n,hp=2): 
    x=rng.standard_normal(n)
    for _ in range(hp): x=np.diff(x,prepend=0)
    return x
def hat(d=0.014): n=int(0.08*SR); return noise(n)*env(n,0.001,d)*0.22
def snare():
    n=int(0.22*SR); t=np.arange(n)/SR
    return (noise(n,1)*env(n,0.001,0.06)*0.45+np.sin(2*np.pi*190*t)*np.exp(-t/0.05)*0.5)
def shaker(): n=int(0.06*SR); return noise(n,2)*env(n,0.01,0.02)*0.12
def nf(m): return 440*2**((m-69)/12)
def saw(f,n,det=(0,)):
    t=np.arange(n)/SR; s=np.zeros(n)
    for d in det:
        ff=f*(1+d)
        for h in range(1,12):
            if ff*h>SR/2.3: break
            s+=np.sin(2*np.pi*ff*h*t+rng.uniform(0,6.28))/h
    return s/len(det)
def pluck(m,dur=0.28):
    n=int(dur*SR); t=np.arange(n)/SR; f=nf(m)
    s=sum(np.sin(2*np.pi*f*h*t)*np.exp(-t*(6+h*5))/h for h in range(1,7))
    return s*env(n,0.002,0.5)
def pad(ch,dur):
    n=int(dur*SR); s=sum(saw(nf(m),n,(-0.004,0,0.004)) for m in ch)
    a=int(0.08*SR); e=np.ones(n); e[:a]=np.linspace(0,1,a); e[-a:]=np.linspace(1,0,a)
    return s*e
# Dm Bb F C
chords=[[62,65,69],[58,62,65],[57,60,65],[55,60,64]]
roots=[38,34,41,36]
mel=[74,72,69,72, 74,77,76,72, 69,72,74,72, 67,69,72,76]  # פנטטוני, פעמה וחצי
BREAK=19
for bar in range(BARS):
    t0=bar*BAR; c=chords[bar%4]; r=roots[bar%4]
    intro= bar==0; brk= bar==BREAK
    add(music,pad(c,BAR),t0,0.05 if not intro else 0.035)
    if intro:
        for k in range(8): add(music,pluck(c[k%3]+12,0.35),t0+k*BEAT/2,0.10+0.02*k)
        x=noise(int(BAR*SR),1); add(drums,x*np.linspace(0,1,len(x))**3*0.10,t0)
        continue
    for b in range(4):
        tb=t0+b*BEAT
        if not brk:
            add(drums,kick(),tb,0.9)
            if b in (1,3): add(drums,snare(),tb,0.55)
            add(drums,hat(),tb+BEAT/2,0.6); add(drums,hat(0.008),tb+BEAT*0.83,0.35)
        add(drums,shaker(),tb+BEAT/4,1); add(drums,shaker(),tb+3*BEAT/4,1)
        # בס מסונקופ
        if not brk:
            for off,ln,g in ((0.5,0.4,0.5),(0.75,0.2,0.3)):
                add(music,saw(nf(r),int(BEAT*ln*SR))*env(int(BEAT*ln*SR),0.004,0.09),tb+off*BEAT,g*0.35)
    # מלודיה: בתיבות 3-7 ו-10-15
    if bar>=3 and not brk:
        for k in range(8):
            m=mel[(bar*8+k)%16]
            if (k+bar)%3!=2: add(music,pluck(m),t0+k*BEAT/2,0.16)
    if brk:
        for k in range(16): add(music,pluck(c[k%3]+24,0.2),t0+k*BEAT/4,0.05+0.06*k/16)
        x=noise(int(BAR*SR),1); add(drums,x*np.linspace(0,1,len(x))**3*0.12,t0)
# סיום
add(music,pad(chords[0]+[50],TAIL+0.4),BARS*BAR,0.08); add(drums,kick(),BARS*BAR,0.9)
for k,m in enumerate([74,77,81,86]): add(music,pluck(m,0.8),BARS*BAR+k*0.09,0.15)
# "נשימה": הפד והבס יורדים מעט על כל קיק
duck=np.ones(N)
for bar in range(1,BARS):
    if bar==BREAK: continue
    for b in range(4):
        i=int((bar*BAR+b*BEAT)*SR); n=int(BEAT*SR); k=np.linspace(0,1,n)**0.6
        duck[i:i+n]=np.minimum(duck[i:i+n],0.45+0.55*k)
mix=drums+music*duck
mix=np.tanh(mix*1.2); mix/=np.max(np.abs(mix))*1.05
fade=int(0.7*SR); mix[-fade:]*=np.linspace(1,0,fade)
# סטריאו קל: השהיה קטנה לערוץ ימין של המוזיקה
d=int(0.012*SR); R=mix.copy(); R[d:]=0.85*mix[d:]+0.15*mix[:-d]
st=np.stack([mix,R],1)
with wave.open('music.wav','wb') as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((st*32767).astype('<i2').tobytes())
print(round(len(mix)/SR,2))
