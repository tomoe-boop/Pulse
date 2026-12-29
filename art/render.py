# blender -b -t 2 -P art/render.py
import bpy as b, math, os
from mathutils import Vector
from math import sin,cos,pi
out=os.path.join(os.path.dirname(os.path.abspath(__file__)),'../ui')
def mat(c,metal=.6,rough=.32,light=0):
 m=b.data.materials.new('finish');m.use_nodes=True
 p=m.node_tree.nodes.get('Principled BSDF').inputs
 p['Base Color'].default_value=(*c,1);p['Metallic'].default_value=metal;p['Roughness'].default_value=rough
 if light:
  p['Emission Color'].default_value=(*c,1);p['Emission Strength'].default_value=light
 return m
def finish(o,m,r):
 o.data.materials.append(m)
 if r:
  f=o.modifiers.new('edge','BEVEL');f.width=r;f.segments=3;f.harden_normals=True
  o.modifiers.new('normal','WEIGHTED_NORMAL')
 return o
def box(x,y,z,w,d,h,m,r=.012,a=0):
 b.ops.mesh.primitive_cube_add(size=1,location=(x,y,z))
 o=b.context.object;o.dimensions=w,d,h;b.ops.object.transform_apply(location=False,rotation=False,scale=True)
 o.rotation_euler.z=a
 return finish(o,m,r)
def disk(x,y,z,r,h,m):
 b.ops.mesh.primitive_cylinder_add(vertices=64,radius=r,depth=h,location=(x,y,z))
 return finish(b.context.object,m,.008)
def label(t,x,y,z,s,m):
 b.ops.object.text_add(location=(x,y,z))
 o=b.context.object;o.data.body=t;o.data.size=s;o.data.align_x='CENTER';o.data.align_y='CENTER';o.data.extrude=.003
 finish(o,m,0)
def setup(eye,span,col):
 global blk,iron,steel,alu,gold,led,trim
 b.ops.wm.read_factory_settings(use_empty=True)
 sc=b.context.scene;sc.render.engine='CYCLES';sc.cycles.samples=32;sc.cycles.max_bounces=4
 sc.cycles.use_denoising=False;sc.render.film_transparent=True
 sc.world=b.data.worlds.new('studio');sc.world.color=(.28,.3,.36)
 sc.render.resolution_x=660;sc.render.resolution_y=480;sc.render.resolution_percentage=100
 b.ops.object.camera_add(location=eye)
 cam=b.context.object;cam.rotation_euler=(-Vector(eye)).to_track_quat('-Z','Y').to_euler()
 cam.data.type='ORTHO';cam.data.ortho_scale=span;sc.camera=cam
 def light(pos,power,size,rgb):
  b.ops.object.light_add(type='AREA',location=pos)
  o=b.context.object;o.rotation_euler=(-Vector(pos)).to_track_quat('-Z','Y').to_euler()
  o.data.energy=power;o.data.size=size;o.data.color=rgb
 light((-4,-3,6),520,4,(.85,.9,1));light((3,4,4),720,3,col);light((1,-3,-1),140,2,col)
 light((-1,5,3),220,2,(.75,.8,1))
 blk=mat((.012,.015,.022),.42);iron=mat((.055,.065,.09));steel=mat((.18,.2,.24));alu=mat((.55,.6,.7));gold=mat((.84,.46,.13),.78)
 led=mat(col,.15,.25,3);trim=mat(col,.55,.3,.32)
def save(name):
 sc=b.context.scene
 sc.render.image_settings.file_format='WEBP';sc.render.image_settings.color_mode='RGBA';sc.render.image_settings.quality=93
 sc.render.filepath=os.path.join(out,name+'.webp');b.ops.render.render(write_still=True)
import sys
rotors='--rotors' in sys.argv
if not rotors and '--gpu-only' not in sys.argv:
 setup((5,-8,7.0),5,(1,.135,.009))
 for i in range(18):
  for j in range(2):
   p=(i-8.5)*.177;v=1.5-j*.2
   for x,y in [(p,-v),(v,p)]:
    box(x,y,-.365,.068,.068,.26,gold,.009)
 for z,w,h,m in [(-.24,3.32,.095,blk),(-.17,3.3,.04,trim),(-.106,3.33,.092,iron),(-.035,3.08,.056,led),(.021,2.95,.072,blk),(.099,2.79,.12,steel),(.226,2.63,.18,alu)]:
  box(0,0,z,w,w,h,m,.047)
 for i in range(15):
  for x,y in [((i-7)*.18,-1.59),(1.59,(i-7)*.18)]:
   box(x,y,-.046,.072,.062,.03,gold,.004)
 label('CPU',0,0,.319,.62,iron)
 for i in range(3): box(-.84,-.74-.09*i,.321,.45-.1*i,.028,.009,steel,.002)
 save('cpu')
def graphics(model):
 triple=model=='trio'
 halo=model=='halo'
 width=7.15 if triple else 5.18
 edge=width/2
 setup((4,-9,9) if triple else (5,-9,8.5),7.85 if triple else 6.15,(.56,.69,.97))
 sc=b.context.scene
 sc.view_settings.view_transform='AgX'
 sc.cycles.samples=48
 sc.cycles.max_bounces=2
 sc.cycles.use_adaptive_sampling=True
 sc.cycles.adaptive_threshold=.055
 sc.cycles.adaptive_min_samples=8
 sc.render.resolution_percentage=150
 black=mat((.005,.006,.009),.65,.36)
 rim=mat((.09,.106,.13),.8,.22)
 carbon=mat((.015,.018,.024),.52,.38)
 light=mat((.74,.86,1),.2,.25,2.1)
 box(0,0,-.32,width,2.19,.1,black,.04)
 box(-edge+2.14,-1.17,-.27,2.7,.3,.061,blk)
 for i in range(38):box(-edge+.87+i*.069,-1.245,-.231,.049,.166,.024,gold,.002)
 for i in range(int(width/.076)-3):box(-edge+.14+i*.076,0,-.084,.034,2,.34,steel,.006)
 box(-edge-.04,0,-.06,.08,2.34,.83,steel,.025)
 for i in range(3):box(-edge-.09,-.71+i*.65,-.08,.08,.51,.22,blk)
 box(0,0,.105,width,2.1,.09,rim,.03)
 box(0,0,.245,width,2.28,.27,black,.095 if triple else .13)
 # Neutral diffusers on the two-fan models receive the current theme in the UI.
 if not triple:
  box(0,-1.14,.235,3.54,.034,.081,iron,.014)
 else:
  box(.52,-1.14,.214,2.4,.035,.038,iron,.012)
 blades=[]
 for x in ([-2.31,0,2.31] if triple else [-1.25,1.25]):
  for r,m,h in [(1.086,rim,.395),(1.05,carbon,.415),(.975,black,.428),(.929,blk,.433)]:
   disk(x,0,h,r,.03,m)
  if halo:
   # The two light rings use the live theme accent in the WebView.
   b.ops.mesh.primitive_torus_add(major_radius=.991,minor_radius=.036,major_segments=128,minor_segments=12,location=(x,0,.454))
   finish(b.context.object,iron,0)
  for i in range(11):
   a=i*2*pi/11
   verts=[]
   for j in range(2):
    for k in range(8):
     f=k/7;rad=.24+f*.671;aa=a+.57*f*f+j*(.45-.18*f)
     verts.append((x+rad*cos(aa),rad*sin(aa),.467+.08*j+.015*sin(pi*f)))
   mesh=b.data.meshes.new('blade');mesh.from_pydata(verts,[],[(k,k+1,k+9,k+8) for k in range(7)])
   o=b.data.objects.new('fan',mesh);b.context.collection.objects.link(o);o.modifiers.new('depth','SOLIDIFY').thickness=.041
   finish(o,rim,.012)
   blades.append((o,x))
  disk(x,0,.536,.306,.122,blk);disk(x,0,.602,.255,.024,steel);disk(x,0,.625,.222,.021,iron)
  label("P",x,0,.64,.335,light)
  for i in (-1,1):
   for j in (-1,1):disk(x+i*1.065,j*.961,.39,.042,.025,steel)
 for sign in (-1,1):
  if triple:
   for j in (-1,1):
    for k in range(3):
     box(sign*(1.15+.134*(k-1)),j*.835,.415,.066,.519,.058,iron if k==1 else rim,.021,.34*j)
  elif halo:
   for j in (-1,1):
    box(.166*sign,j*.727,.424,.095,.786,.08,steel,.026,sign*j*.37)
  else:
   box(0,sign*.815,.406,.64,.59,.049,carbon,.025,-.34*sign)
   for i in range(5):box(sign*(2.37-i*.083),-1.14,.26,.033,.062,.157,alu,.008)
   for i in (-1,0,1):
    box(.184*i,sign*.815,.447,.099,.55,.055,iron if i==0 else steel,.022,-.34*sign)
 if not rotors:
  save(model)
  return
 # One blade pitch forms a seamless loop. Hubs stay fixed to the shroud.
 from mathutils import Matrix
 sc=b.context.scene
 sc.render.resolution_percentage=100
 sc.render.use_persistent_data=True
 sc.cycles.samples=24
 sc.render.image_settings.file_format='PNG'
 sc.render.image_settings.color_mode='RGBA'
 folder=os.path.join(out,'../artifacts/rotors',model)
 os.makedirs(folder,exist_ok=True)
 for i in range(12):
  for o,x in blades:
   center=Matrix.Translation((x,0,0))
   o.matrix_world=center @ Matrix.Rotation(i*2*pi/(11*12),4,'Z') @ center.inverted()
  sc.render.filepath=os.path.join(folder,str(i)+'.png')
  b.ops.render.render(write_still=True)

for model in ('gpu','trio','halo'):
 if '--trio' in sys.argv and model!='trio':continue
 if "--duo" not in sys.argv or model=="gpu":graphics(model)
if rotors or '--gpu-only' in sys.argv:sys.exit(0)
# Black anodised DIMMs. The UI animates just the two diffusers.
setup((-5,-9,10),7.05,(.48,.65,1))
b.context.scene.view_settings.view_transform='AgX'
shell=mat((.004,.005,.007),.63,.43)
shell.node_tree.nodes["Principled BSDF"].inputs["Specular IOR Level"].default_value=.12
diffuser=mat((.28,.32,.4),.15,.36)
for side in (-1,1):
 y=.78*side;x=-.34*side
 box(x,y,-.02,5.75,1.42,.09,blk,.03)
 for i in range(68):
  if i!=31:box(x-2.78+i*.083,y-.634,.03,.063,.17,.015,gold,.003)
 box(x,y+.06,.106,5.68,1.12,.16,iron,.04)
 box(x,y+.75,.21,5.71,.31,.25,diffuser,.11)
 box(x,y+.066,.208,5.79,1.12,.23,shell,.108)
 for sign in (-1,1):
  for i in range(3):
   box(x+sign*(2.39-i*.19),y+.06,.329,.065,.51,.015,steel,.007,-.45)
 label('P U L S E',x,y+.093,.33,.365,alu)
 box(x,y-.23,.326,3.55,.032,.014,steel,.005)
save('ram')
