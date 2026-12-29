"""Export the deterministic WPF demonstration. All numbers in samples are fictitious."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
import subprocess,shutil,sys
cwd=Path(__file__).resolve().parent
out=cwd.parent/'outputs'
out.mkdir(exist_ok=True)
folder=cwd/'alerts/samples'
import imageio_ffmpeg
ff=shutil.which('ffmpeg') or imageio_ffmpeg.get_ffmpeg_exe()
def font(size,b=False):
    return ImageFont.truetype('C:/Windows/Fonts/msyh'+('bd' if b else '')+'.ttc',size)
big=font(34,True)
small=font(24)
symbols=font(22)
background=Image.new('RGB',(600,876),'#e4edf6')
draw=ImageDraw.Draw(background)
for j in range(876):
    f=j/876
    draw.line([(0,j),(600,j)],tuple(round(a*(1-f)+b*f) for a,b in zip((239,245,250),(211,225,236))))
draw.text((300,48),'卡尔顿   /   Codex',font=small,anchor='mm',fill='#476078')
draw.text((300,826),'任务与额度均为演示数据',font=symbols,anchor='mm',fill='#526981')
p=subprocess.Popen([ff,'-loglevel','error','-y','-f','rawvideo','-pix_fmt','rgb24','-s','600x876','-framerate','60','-i','-','-pix_fmt','yuv420p','-c:v','libx264','-crf','15','-movflags','+faststart',str(out/'Kalton-Live.mp4')],stdin=subprocess.PIPE)
gif=[]
for i in range(1542):
    with Image.open(folder/('%03d.png'%i)) as c:
        bg=background.copy()
        # WPF scene coordinates are preserved, including notification clearance.
        frame=c.convert('RGBA').resize((358,665),Image.Resampling.LANCZOS)
        bg.paste(frame,(121,60),frame)
    label=next(s for end,s in [(60,'空闲时睡觉'),(120,'拖动时点头'),(240,'1项运行中  ·  1条未读'),(360,'3项运行中  ·  2条未读'),(480,'6项运行中  ·  4条未读'),(542,'任务完成  ·  3条未读'),(600,'空闲  ·  3条未读'),(708,'单击  ·  25%概率冒爱心'),(756,'双击摇一摇'),(804,'单击跳跃'),(876,'歪头'),(1026,'单击  ·  25%概率双人转圈'),(1116,'等待授权  ·  左右张望'),(1206,'任务失败  ·  耷拉耳朵'),(1296,'额度提醒  ·  剩余不足两成'),(1386,'额度提醒  ·  剩余不足一成'),(1542,'睡梦泡泡')] if i<end)
    ImageDraw.Draw(bg).text((300,762),label,fill='#203248',font=big,anchor='mm')
    p.stdin.write(bg.tobytes())
    if i%2==0:gif.append(bg.resize((300,438),Image.Resampling.LANCZOS))
p.stdin.close()
assert p.wait()==0
gif[0].save(out/'Kalton-Live.gif',save_all=True,append_images=gif[1:],duration=[30,30,40]*257,loop=0,optimize=True,disposal=1)
subprocess.run([ff,'-v','error','-i',str(out/'Kalton-Live.mp4'),'-f','null','-'],check=True)
sys.path.insert(0,str(cwd/'restore'))
from verify import decode
from turn import here
data=(cwd/'live/motion.dat').read_bytes()
for c,frames in enumerate(decode(data)):
    if c==13:
        duet=[]
        for i in range(126):
            im=Image.fromarray(frames[round(i*359/125)],'RGBa').convert('RGBA')
            bg=Image.new('RGB',(224,224),'#E4EEF6')
            bg.paste(im,(16,-31),im)
            duet.append(bg.resize((336,336),Image.Resampling.LANCZOS))
        duet[0].save(out/'Kalton-duet.gif',save_all=True,append_images=duet[1:],duration=[20]*125+[360],loop=0,disposal=1,optimize=True)
    if c!=8:continue
    hug=[]
    for i in range(83):
        im=Image.fromarray(frames[round(i*233/82)],'RGBa').convert('RGBA')
        bg=Image.new('RGB',(224,210),'#E4EEF6')
        bg.paste(im,(16,-47),im)
        hug.append(bg.resize((336,315),Image.Resampling.LANCZOS))
    hug[0].save(out/'Kalton-hug.gif',save_all=True,append_images=hug[1:],duration=[20]*82+[480],loop=0,disposal=1,optimize=True)
print('OK')
