const { chromium } = require('playwright'); const { spawn } = require('child_process');
(async () => {
  const FPS=30, DUR=parseFloat(process.argv[2]||'23.7'), only=process.argv[3];
  const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
  await p.goto('file:///tmp/claude-0/promovid/promo.html'); await p.waitForTimeout(500);
  if (only) { for (const t of only.split(',')) { await p.evaluate(x=>render(x), +t); await p.screenshot({ path: `/tmp/claude-0/promovid/f_${t}.png` }); } await b.close(); return; }
  const ff = spawn('ffmpeg', ['-y','-loglevel','error','-f','image2pipe','-framerate',''+FPS,'-i','-','-i','music.wav','-c:v','libx264','-pix_fmt','yuv420p','-crf','20','-preset','medium','-c:a','aac','-b:a','192k','-shortest','-movflags','+faststart','promo.mp4'], { cwd: '/tmp/claude-0/promovid', stdio: ['pipe','inherit','inherit'] });
  const n=Math.round(DUR*FPS);
  for (let i=0;i<n;i++){ await p.evaluate(x=>render(x), i/FPS); const buf=await p.screenshot({ type:'jpeg', quality:92 }); if(!ff.stdin.write(buf)) await new Promise(r=>ff.stdin.once('drain',r)); }
  ff.stdin.end(); await new Promise(r=>ff.on('close',r)); await b.close();
})();
