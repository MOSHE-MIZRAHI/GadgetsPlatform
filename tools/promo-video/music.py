# מוזיקת קצב מקורית לסרטון התדמית: 110 BPM, סינתזה בקוד (ללא דגימות חיצוניות)
import numpy as np, wave
SR=44100; BPM=110; BEAT=60/BPM; BAR=4*BEAT
BARS=14; TAIL=1.6
N=int((BARS*BAR+TAIL)*SR)
mix=np.zeros(N); rng=np.random.default_rng(7)
def add(sig,t,gain=1.0):
    i=int(t*SR); j=min(N,i+len(sig))
    if i<N: mix[i:j]+=sig[:j-i]*gain
def env(n,a=0.003,d=0.2):
    t=np.arange(n)/SR; e=np.exp(-t/d); k=int(a*SR)
    if k>0: e[:k]*=np.linspace(0,1,k)
    return e
def kick():
    n=int(0.35*SR); t=np.arange(n)/SR
    f=45+110*np.exp(-t/0.035); ph=2*np.pi*np.cumsum(f)/SR
    return np.sin(ph)*np.exp(-t/0.16)+0.3*np.sin(ph)*np.exp(-t/0.01)
def hat(open_=False):
    n=int((0.18 if open_ else 0.05)*SR); x=rng.standard_normal(n); x=np.diff(x,prepend=0); x=np.diff(x,prepend=0)
    return x*env(n,0.001,0.06 if open_ else 0.012)*0.25
def clap():
    n=int(0.25*SR); x=rng.standard_normal(n); x=x-np.convolve(x,np.ones(8)/8,'same')
    e=env(n,0.001,0.07)
    for k in (0.0,0.011,0.022): e+=np.exp(-np.maximum(np.arange(n)/SR-k,0)/0.006)*(np.arange(n)/SR>=k)*0.6
    return x*e*0.5
def tone(freq,dur,harm=8,dec=0.25,detune=0.0,a=0.004):
    n=int(dur*SR); t=np.arange(n)/SR; s=np.zeros(n)
    for d in ([0] if detune==0 else [-detune,0,detune]):
        f=freq*(1+d)
        for h in range(1,harm+1):
            if f*h>SR/2.2: break
            s+=np.sin(2*np.pi*f*h*t+rng.uniform(0,6.28))/h
    return s*env(n,a,dec)
def nf(m): return 440*2**((m-69)/12)
# אקורדים: Am F C G (מ' 57=A3)
chords=[[57,60,64],[53,57,60],[48,52,55],[55,59,62]]
roots=[45,41,48,43]
for bar in range(BARS):
    t0=bar*BAR; c=chords[bar%4]; r=roots[bar%4]
    intro = bar==0
    for b in range(4):
        tb=t0+b*BEAT
        if not intro:
            add(kick(),tb,0.95)
            add(hat(True),tb+BEAT/2,0.55)
            add(hat(),tb+BEAT/4,0.35); add(hat(),tb+3*BEAT/4,0.35)
            if b in (1,3): add(clap(),tb,0.7)
            # בס בין הפעמות
            add(tone(nf(r-12),BEAT/2*0.9,harm=6,dec=0.12),tb+BEAT/2,0.55)
            add(tone(nf(r-12),BEAT/4,harm=6,dec=0.06),tb+3*BEAT/4,0.35)
        # סטאבים של אקורד (מסונכרנים)
        for st in (0,0.75*BEAT) if not intro else (0,):
            for m in c: add(tone(nf(m+12),0.3,harm=7,dec=0.12 if not intro else 0.4,detune=0.006),tb+st,0.13 if not intro else 0.09)
    # ארפג'יו מהיר בחלק השני
    if bar>=5:
        seq=[c[0]+24,c[1]+24,c[2]+24,c[1]+24]
        for k in range(16):
            add(tone(nf(seq[k%4]),BEAT/4,harm=4,dec=0.07),t0+k*BEAT/4,0.10)
    if intro:
        # ריזר: רעש עולה לקראת הדרופ
        n=int(BAR*SR); x=rng.standard_normal(n); x=np.diff(x,prepend=0)
        add(x*np.linspace(0,1,n)**2*0.12,t0)
        for k in range(8): add(kick()*0.5,t0+2*BEAT+k*BEAT/4,0.25+0.05*k)
# אקורד סיום מתמשך
for m in chords[0]+[45]: add(tone(nf(m+12),TAIL+0.3,harm=7,dec=0.7,detune=0.006),BARS*BAR,0.14)
add(kick(),BARS*BAR,0.9)
# מאסטר: דחיסה רכה + נרמול + פייד אאוט
mix=np.tanh(mix*1.1); mix/=np.max(np.abs(mix))*1.05
fade=int(0.6*SR); mix[-fade:]*=np.linspace(1,0,fade)
st=np.stack([mix,mix],1)
with wave.open('music.wav','wb') as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((st*32767).astype('<i2').tobytes())
print(len(mix)/SR)
