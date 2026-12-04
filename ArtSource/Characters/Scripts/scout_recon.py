"""Build the original Scout recon art in Blender, in metres, facing -Y.

Run from Blender 5.3: blender -b -P ArtSource/Characters/Scripts/scout_recon.py
The .blend retains named skin sections, sockets and editable skeletal actions.
"""
import bpy
from math import sin, cos, pi, radians, sqrt
from mathutils import Vector, Matrix, Quaternion
from pathlib import Path
import random
import struct
import zlib
import math

V = Vector
repo = Path(__file__).resolve().parents[3]
art = repo / "CargoSquad/Assets/_CargoSquad/Characters/Survivors/Scout"
source = repo / "ArtSource/Characters/Survivors/Scout/Blender/Scout_Recon.blend"
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = 24
rng = random.Random(402)
# A 4x4 field atlas. Each 32px swatch has an independent palette and wear pattern.
colors = dict(umber="453127", hair="75482e", ochre="b67a48", face="dc9b70",
              canvas="796749", moss="554e38", leather="764c34", web="ac8657",
              ink="28272b", trouser="504848", plate="685455", steel="9b9390",
              red="a43d39", fold="702c31", lens="526571", linen="c1a98a")
names = list(colors)
pixels = [[[0, 0, 0] for x in range(128)] for y in range(128)]
for idx, name in enumerate(names):
    rgb = bytes.fromhex(colors[name])
    ox, oy = idx % 4 * 32, idx // 4 * 32
    def dab(x, y, value):
        pixels[127-oy-y%32][ox+x%32] = [max(0, min(255, int(c*value))) for c in rgb]
    for y in range(32):
        for x in range(32):
            dab(x, y, 1)
    for i in range(105):
        x, y = rng.randrange(32), rng.randrange(32)
        v = rng.choice([.78,.86,.94,1.07,1.17])
        if name == 'face':
            v = (v+1)/2
        for dx in range(rng.choice([1,1,2,3,4])):
            dab(x+dx,y,v)
            if dx == 1 and i%3 == 0:
                dab(x+dx,y+1,v)
def chunk(kind, data):
    return struct.pack(">I", len(data))+kind+data+struct.pack(">I",zlib.crc32(kind+data))
atlas = art/"Materials/Recon_FieldAtlas.png"
atlas.write_bytes(b"\x89PNG\r\n\x1a\n"+chunk(b'IHDR', struct.pack(">IIBBBBB",128,128,8,2,0,0,0))
                  +chunk(b'IDAT',zlib.compress(b''.join(b'\0'+bytes(sum(row,[])) for row in pixels)))
                  +chunk(b'IEND',b''))
mat = bpy.data.materials.new("Recon_FieldAtlas")
mat.use_nodes = True
tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
tex.image = bpy.data.images.load(str(atlas))
tex.image.pack()
tex.interpolation = 'Closest'
bsdf = mat.node_tree.nodes.get("Principled BSDF")
mat.node_tree.links.new(tex.outputs['Color'],bsdf.inputs['Base Color'])
bsdf.inputs['Roughness'].default_value = .88

# All shapes have authored planar UVs, with constant texel density on small details.
section = "Jacket"
bind = "Chest"
pieces = {}
def mesh(label, verts, faces, color):
    key = section
    if key not in pieces:
        pieces[key] = ([], [], [], [])
    pts, polys, uvs, weights = pieces[key]
    offset = len(pts)
    verts = list(map(V, verts))
    pts.extend(verts)
    weights.extend([bind]*len(verts))
    tile = names.index(color)
    for face in faces:
        polys.append([offset+i for i in face])
        vs = [verts[i] for i in face]
        normal = (vs[1]-vs[0]).cross(vs[2]-vs[0])
        axis = max(range(3),key=lambda a:abs(normal[a]))
        a,b = [(1,2),(0,2),(0,1)][axis]
        mn = [min(v[k] for v in vs) for k in (a,b)]
        span = max(max(v[k] for v in vs)-m for k,m in zip((a,b),mn))
        scale = min(112,29/max(.001,span))
        dx,dy = (rng.uniform(.6, max(.61,31-span*scale)) for _ in range(2))
        uvs.extend([((32*(tile%4)+dx+(v[a]-mn[0])*scale)/128,
                     (32*(tile//4)+dy+(v[b]-mn[1])*scale)/128) for v in vs])

def shell(label, rows, col, n=10):
    # Each ring is (height, x radius, depth radius, centre x, centre y).
    verts = [(x+rx*sin(2*pi*(i+.5)/n), y-ry*cos(2*pi*(i+.5)/n), z)
             for z,rx,ry,x,y in rows for i in range(n)]
    faces = [list(reversed(range(n)))]
    faces += [(j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i)
              for j in range(len(rows)-1) for i in range(n)]
    faces += [list(range(len(verts)-n,len(verts)))]
    mesh(label,verts,faces,col)

def oval(label, c, size, col, n=10):
    x,y,z=c
    a,b,h=(v/2 for v in size)
    shell(label,[(z+h*k,a*r,b*r,x,y) for k,r in
                 [(-1,.42),(-.66,.86),(-.12,1),(.52,.92),(1,.48)]],col,n)

def block(label,c,size,col,tilt=(0,0,0),bevel=.15):
    from mathutils import Euler
    rot=Euler(tuple(radians(a) for a in tilt)).to_matrix()
    a,b,h=(v/2 for v in size)
    d=min(a,b,h)*bevel
    profile=[(-a+d,-b),(a-d,-b),(a,-b+d),(a,b-d),(a-d,b),(-a+d,b),(-a,b-d),(-a,-b+d)]
    verts=[V(c)+rot@V((x*s,y*s,z)) for z,s in [(-h,.90),(-h+d,1),(h-d,1),(h,.90)] for x,y in profile]
    faces=[list(reversed(range(8)))]+[(8*j+i,8*j+(i+1)%8,8*(j+1)+(i+1)%8,8*(j+1)+i) for j in range(3) for i in range(8)]+[list(range(24,32))]
    mesh(label,verts,faces,col)

def tube(label,a,b,r1,r2,col,n=8,flat=1):
    a,b=V(a),V(b)
    dz=(b-a).normalized()
    ref=V((1,0,0)) if abs(dz.x)<.85 else V((0,1,0))
    u=(ref-dz*ref.dot(dz)).normalized()
    v=dz.cross(u)
    vs=[p+r*(cos(i*2*pi/n)*u+flat*sin(i*2*pi/n)*v) for p,r in [(a,r1),(b,r2)] for i in range(n)]
    mesh(label,vs,[list(reversed(range(n)))]+[(i,(i+1)%n,n+(i+1)%n,n+i) for i in range(n)]+[list(range(n,n*2))],col)

def ribbon(label,path,width,col):
    # Folded, double-sided textile strips.
    vs=[]
    for (x,y,z),w in zip(path,width):
        vs.extend([(x-w/2,y,z),(x,y-.009,z+.005),(x+w/2,y+.002,z)])
    faces=[(i,i+1,i+4,i+3) for j in range(len(path)-1) for i in [3*j,3*j+1]]
    mesh(label,vs,faces+[tuple(reversed(f)) for f in faces],col)

def pouch(x,y,z,w,h,tilt=0):
    block("gusset",(x,y,z),(w,.065,h),"leather",(0,tilt,0))
    block("waxed flap",(x,y-.036,z+h*.19),(w*1.04,.016,h*.43),"web",(0,tilt,0))
    block("clasp",(x,y-.047,z+.003),(w*.22,.012,.021),"ink")

bones={}
def bone(name,a,b,parent=None):
    bones[name]=(V(a),V(b),parent)
bone("Hips",(0,0,.84),(0,0,1.01))
bone("Spine",(0,0,1.01),(0,-.006,1.17),"Hips")
bone("Chest",(0,-.006,1.17),(0,0,1.36),"Spine")
bone("Head",(0,0,1.36),(0,0,1.66),"Chest")
mount=V((-.106,-.205,1.056))
bone("WeaponDriver",mount,mount+V((0,-.12,0)),"Chest")
for s,side in [(-1,"R"),(1,"L")]:
    shoulder=V((s*.181,0,1.294))
    elbow=V((s*.262,.006,1.059))
    wrist=V((s*.291,-.016,.84))
    hip=V((s*.082,.005,.86))
    knee=V((s*.095,-.024,.493))
    ankle=V((s*.102,.01,.118))
    for n,a,b,parent in [("Arm",shoulder,elbow,"Chest"),("Forearm",elbow,wrist,"Arm."+side),
                         ("Hand",wrist,wrist+V((0,-.012,-.095)),"Forearm."+side),
                         ("Thigh",hip,knee,"Hips"),("Shin",knee,ankle,"Thigh."+side),
                         ("Boot",ankle,ankle+V((0,-.14,-.045)),"Shin."+side)]:
        bone(n+"."+side,a,b,parent)

section="Field jacket and harness"
bind="Spine"
shell("waist",[(.865,.126,.087,0,.005),(.90,.149,.105,0,.004),(1.04,.145,.098,0,0),(1.18,.161,.11,0,0)],"canvas")
bind="Chest"
shell("jacket",[(1.055,.14,.102,0,0),(1.125,.162,.12,0,-.004),(1.24,.189,.126,0,0),(1.30,.182,.111,0,.006),(1.346,.101,.08,0,.003)],"canvas")
for s in [-1,1]:
    ribbon("shoulder webbing",[(s*.063,-.105,1.065),(s*.102,-.126,1.17),(s*.154,-.098,1.282),(s*.14,-.038,1.318),(s*.13,.054,1.317),(s*.086,.119,1.13)],[.039]*6,"leather")
    block("strap slider",(s*.126,-.124,1.215),(.051,.019,.032),"steel",(0,s*18,0))
    block("strap centre",(s*.126,-.137,1.215),(.035,.009,.016),"umber",(0,s*18,0))
ribbon("cross belt",[(-.132,-.07,1.286),(-.055,-.123,1.22),(.054,-.135,1.149),(.127,-.107,1.077)],[.033]*4,"web")
bind="Hips"
shell("belt",[(.899,.149,.11,0,.002),(.947,.152,.112,0,.002)],"umber")
block("belt buckle",(0,-.108,.925),(.067,.023,.036),"steel")
for x in [-.118,.111]:
    pouch(x,-.077,.907,.069,.085)
section="Scarf"
bind="Chest"
shell("rolled scarf",[(1.281,.116,.099,.012,-.014),(1.311,.137,.122,0,-.014),(1.355,.13,.113,-.006,-.012),(1.40,.102,.092,0,0)],"red",12)
shell("scarf welt",[(1.328,.139,.12,.001,-.013),(1.343,.138,.121,0,-.014),(1.351,.132,.119,0,-.012)],"fold",12)
ribbon("neck drape",[(-.075,-.095,1.358),(0,-.147,1.305),(.074,-.121,1.278),(.103,-.092,1.255)],[.068,.114,.074,.025],"red")
for i in range(2):
    ribbon("frayed scarf tail",[(.068,.073,1.375),(.141,.119,1.328),(.186+i*.008,.141,1.26),(.215+i*.014,.168,1.23-i*.036)],[.05,.048,.044,.006],"fold" if i else "red")
section="Face"
bind="Head"
oval("neck",(0,0,1.379),(.14,.135,.13),"face")
shell("temples cheeks and jaw",[(1.386,.071,.078,0,-.018),(1.403,.095,.108,0,-.014),(1.448,.112,.117,0,-.013),(1.511,.127,.130,0,-.004),(1.586,.121,.125,0,0),(1.633,.097,.107,0,0)],"face",12)
shell("cropped beard",[(1.383,.064,.078,0,-.022),(1.399,.095,.108,0,-.018),(1.424,.111,.118,0,-.013),(1.445,.115,.116,0,-.01)],"umber",12)
for s in [-1,1]:
    oval("ear",(s*.119,.001,1.488),(.042,.055,.081),"face",8)
    block("sideburn",(s*.111,-.042,1.465),(.024,.042,.087),"umber",(0,s*5,0))
    block("eye shadow",(s*.049,-.126,1.51),(.064,.011,.017),"umber",(0,-s*7,s*12))
    block("eye",(s*.048,-.133,1.51),(.043,.009,.009),"linen",(0,-s*6,s*12))
    block("iris",(s*.04,-.139,1.509),(.014,.009,.014),"ink")
    block("brow",(s*.05,-.131,1.533),(.063,.015,.014),"umber",(0,-s*12,s*12))
oval("nose",(0,-.135,1.482),(.043,.051,.061),"face",7)
block("moustache",(0,-.135,1.45),(.066,.013,.013),"umber")
block("lower lip",(0,-.135,1.437),(.043,.009,.009),"face")
section="Hair and survey goggles"
shell("hair cap",[(1.536,.115,.121,0,.013),(1.58,.132,.137,0,.008),(1.626,.131,.127,-.006,.008),(1.665,.106,.10,-.009,.012),(1.685,.056,.06,-.014,0)],"umber",12)
# Layered triangular swept locks have a central ridge and a tapered, irregular tip.
def lock(a,b,w,col):
    a,b=V(a),V(b)
    outward=V((a.x,a.y,.045)).normalized()
    lateral=(b-a).cross(outward).normalized()*w
    vs=[a+lateral,a-lateral,a+outward*.022,b,(a+b)*.5+outward*.023]
    mesh("swept lock",vs,[(0,2,4),(2,1,4),(1,3,4),(3,0,4),(0,3,1),(0,1,2)],col)
for i in range(25):
    t=i*2*pi/25
    x,y=sin(t),-cos(t)
    z=1.616+rng.uniform(-.016,.016)
    lock((x*.105,y*.102,z),(x*.139-.024,y*.136+.026,z-(.057 if y<-.5 else .095)-rng.random()*.028),.027+rng.random()*.011,"hair" if i%3 else "umber")
for i in range(16):
    t=i*2*pi/16
    x,y=sin(t),-cos(t)
    lock((x*.048+.005,y*.050,1.661),(x*.117-.032,y*.096+.027,1.684+rng.uniform(-.036,.026)),.038,"ochre" if i%5==0 else "hair")
shell("goggle band",[(1.571,.136,.14,0,.004),(1.59,.137,.141,0,.004)],"ink",16)
for s in [-1,1]:
    for y,w,h,col in [(-.128,.103,.061,"umber"),(-.141,.094,.055,"web"),(-.152,.078,.042,"ink"),(-.160,.064,.030,"lens")]:
        block("goggle", (s*.053,y,1.594),(w,.017,h),col,(8,s*-8,s*12),.44)
    block("glass reflection",(s*.052-.009,-.171,1.60),(.027,.005,.006),"linen",(0,-20,s*12))
block("nose bridge",(0,-.143,1.59),(.026,.023,.02),"steel")
# Uneven crown, occipital layers and two displaced forelocks break up the goggle band.
for i in range(17):
    angle=2*pi*i/17
    sx,sy=sin(angle),-cos(angle)
    start=(sx*.082-.008,sy*.080,1.651+rng.uniform(-.01,.012))
    end=(sx*.143-.036,sy*.143+.015,1.619+rng.uniform(-.026,.025))
    lock(start,end,.036,"hair" if i%3 else "ochre")
for i in range(13):
    angle=pi*(.50+i/12)
    sx,sy=sin(angle),-cos(angle)
    lock((sx*.105,sy*.113,1.56),(sx*.123-.015,sy*.126+.016,1.467+rng.uniform(-.024,.024)),.031,"hair" if i%3 else "umber")
lock((-.075,-.086,1.647),(-.14,-.112,1.522),.034,"hair")
lock((.061,-.107,1.633),(.112,-.119,1.544),.022,"hair")

section="Rucksack and trail kit"
bind="Chest"
block("pack body",(0,.143,1.138),(.252,.129,.293),"moss",(4,0,0),.45)
block("front pocket",(0,.215,1.108),(.177,.045,.135),"leather",(4,0,0),.4)
block("pocket flap",(0,.238,1.145),(.185,.016,.061),"web")
for s in [-1,1]:
    block("compression strap",(s*.076,.219,1.164),(.025,.019,.233),"umber",(5,0,0))
    block("strap clasp",(s*.076,.235,1.124),(.035,.019,.034),"steel")
    block("strap tongue",(s*.076,.247,1.127),(.019,.008,.019),"leather")
tube("rolled blanket",(-.15,.151,1.294),(.15,.151,1.294),.061,.061,"web",12)
for x in [-.096,.091]:
    tube("bedroll strap",(x-.014,.151,1.294),(x+.014,.151,1.294),.065,.065,"umber",12)
for x in [-.152,.152]:
    for j,c in [(0,"leather"),(1,"web"),(2,"umber"),(3,"ochre")]:
        xx=x+math.copysign(j*.0015,x)
        tube("rolled canvas end",(xx,.151,1.294),(xx+math.copysign(.003,x),.151,1.294),.049-j*.011,.049-j*.011,c,10)
block("radio",(-.137,.148,1.169),(.075,.071,.143),"ink",(0,-6,0))
block("radio dial",(-.171,.15,1.198),(.012,.04,.023),"lens")
tube("whip antenna",(-.145,.151,1.229),(-.167,.165,1.461),.008,.004,"ink")
for i in range(4):
    block("speaker grille",(-.176,.15,1.167-i*.008),(.006,.037,.003),"steel")
# Paired compact optics below the chest strap.
for x in [-.031,.028]:
    tube("binocular barrel",(x,-.141,1.169),(x,-.153,1.079),.022,.028,"ink",8)
    tube("objective rim",(x,-.153,1.083),(x,-.154,1.071),.029,.029,"steel",8)
block("optics bridge",(0,-.142,1.13),(.063,.023,.019),"plate")
for s,side in [(-1,"R"),(1,"L")]:
    def at(n,t=0):
        a,b,_=bones[n+"."+side]
        return a.lerp(b,t)
    section="Sleeves and gloves"
    bind="Arm."+side
    oval("shoulder",at("Arm",.09),(.151,.165,.143),"canvas")
    tube("sleeve",at("Arm",.08),at("Arm",.83),.073,.056,"canvas",10)
    tube("rolled sleeve",at("Arm",.70),at("Arm",.87),.065,.060,"linen",10)
    tube("elbow",at("Arm",.85),at("Arm",1.03),.053,.049,"face")
    block("shoulder reinforcement",at("Arm",.25)+V((s*.052,0,0)),(.028,.106,.092),"leather",(0,-s*16,0))
    block("rescue patch",at("Arm",.25)+V((s*.067,0,0)),(.014,.074,.063),"red",(0,-s*16,0))
    a=at("Arm",.25)+V((s*.075,0,0))
    for y0,z0,y1,z1 in [(-.024,-.014,-.009,.01),(-.009,.01,0,-.002),(0,-.002,.011,.017),(.011,.017,.024,-.011)]:
        tube("patch embroidery",a+V((0,y0,z0)),a+V((0,y1,z1)),.003,.003,"linen",5)
    bind="Forearm."+side
    oval("elbow joint",at("Forearm",.01),(.104,.102,.098),"face")
    tube("forearm",at("Forearm",0),at("Forearm",.89),.053,.041,"face",9)
    tube("wrist guard",at("Forearm",.66),at("Forearm",1.02),.049,.044,"ink",9)
    tube("glove strap",at("Forearm",.76),at("Forearm",.84),.051,.05,"leather",9)
    bind="Hand."+side
    p=at("Hand",.47)
    oval("palm",p,(.074,.084,.11),"ink",8)
    for i in range(3):
        block("knuckles",p+V((s*.018,-.029,.025-i*.023)),(.051,.028,.017),"leather",(0,s*8,0))
    oval("thumb",p+V((-s*.03,-.014,.012)),(.038,.047,.053),"face",7)

    section="Field trousers and boots"
    bind="Thigh."+side
    tube("upper thigh",at("Thigh",-.04),at("Thigh",.48),.088,.083,"trouser",10,1.12)
    tube("lower thigh",at("Thigh",.48),at("Thigh",1),.084,.062,"trouser",10,1.1)
    tube("thigh strap",at("Thigh",.50),at("Thigh",.58),.086,.084,"umber",10,1.13)
    pouch(s*.126,-.051,.714,.085,.122,s*7)
    bind="Shin."+side
    oval("knee",at("Shin",.025),(.133,.149,.141),"trouser")
    tube("calf",at("Shin",.06),at("Shin",.65),.068,.061,"trouser",10)
    tube("ankle",at("Shin",.63),at("Shin",1),.060,.047,"trouser",9)
    knee=at("Shin",.05)
    block("knee cup",knee+V((0,-.058,0)),(.105,.051,.122),"umber",(-8,0,0),.5)
    block("knee plate",knee+V((0,-.085,.004)),(.085,.015,.089),"plate",(-8,0,0),.7)
    for t in [.48,.65]:
        tube("gaiter binding",at("Shin",t),at("Shin",t+.06),.066,.064,"web",9)
    tube("high boot",at("Shin",.65),at("Shin",1.06),.061,.053,"umber",9)
    bind="Boot."+side
    x=s*.102
    shell("boot",[(.017,.067,.119,x,-.042),(.045,.069,.125,x,-.044),(.080,.065,.118,x,-.038),(.123,.056,.080,x,-.006),(.147,.049,.056,x,.003)],"leather",10)
    shell("tread",[(.000,.069,.124,x,-.044),(.027,.070,.126,x,-.044)],"ink",10)
    block("toe cap",(x,-.125,.062),(.113,.078,.051),"plate",(12,0,0),.55)
    for i in range(3):
        block("laces",(x,-.073+i*.013,.091+i*.014),(.065,.012,.008),"web",(0,0,(-1)**i*12))

section="ScoutWeapon"
bind=None
# Local space origin is the trigger-hand wrist. The visible prop is independent.
block("receiver",(0,-.079,.041),(.057,.213,.069),"plate",(0,0,0),.5)
block("upper receiver",(0,-.095,.081),(.052,.232,.03),"ink")
block("slim butt",(0,.082,.058),(.037,.119,.034),"plate",(-5,0,0))
block("butt pad",(0,.146,.044),(.049,.023,.082),"ink",(-8,0,0))
block("grip",(0,.006,-.015),(.041,.047,.094),"umber",(-15,0,0))
block("magazine",(0,-.084,-.023),(.04,.048,.116),"ink",(-9,0,0))
block("magazine shoe",(0,-.074,-.078),(.046,.05,.012),"steel",(-9,0,0))
block("fore end",(0,-.214,.048),(.062,.111,.057),"ink",(0,0,0),.5)
for y in [-.176,-.196,-.216,-.236,-.256]:
    block("handguard rib",(0,y,.049),(.066,.009,.059),"plate")
tube("barrel",(0,-.255,.059),(0,-.317,.059),.016,.016,"steel",10)
tube("muzzle shroud",(0,-.312,.059),(0,-.355,.059),.023,.022,"ink",10)
tube("bore",(0,-.355,.059),(0,-.356,.059),.013,.013,"umber",10)
block("optic base",(0,-.066,.106),(.034,.049,.024),"steel")
tube("tube sight",(0,-.027,.129),(0,-.115,.129),.024,.024,"ink",10)
tube("optic glass",(0,-.115,.129),(0,-.118,.129),.018,.018,"lens",10)

armdata=bpy.data.armatures.new("Scout skeleton")
rig=bpy.data.objects.new("ReconRig",armdata)
scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active=rig
rig.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
for name,(a,b,parent) in bones.items():
    eb=armdata.edit_bones.new(name)
    eb.head=a
    eb.tail=b
    if parent:
        eb.parent=armdata.edit_bones[parent]
bpy.ops.object.mode_set(mode="OBJECT")
rig.show_in_front=True
rig.data.display_type='STICK'
body=[]
for name,(pts,faces,uvs,weights) in pieces.items():
    data=bpy.data.meshes.new(name)
    data.from_pydata(pts,[],faces)
    data.update()
    uv=data.uv_layers.new(name="FieldAtlas")
    uv.data.foreach_set("uv",[c for pair in uvs for c in pair])
    obj=bpy.data.objects.new(name,data)
    scene.collection.objects.link(obj)
    data.materials.append(mat)
    if name=="ScoutWeapon":
        gun=obj
        continue
    obj.parent=rig
    for name in sorted(set(weights)):
        group=obj.vertex_groups.new(name=name)
        group.add([i for i,w in enumerate(weights) if w==name],1.0,'REPLACE')
    mod=obj.modifiers.new("Scout skin",'ARMATURE')
    mod.object=rig
    body.append(obj)

def empty(name,parent,p):
    e=bpy.data.objects.new(name,None)
    scene.collection.objects.link(e)
    e.parent=parent
    e.empty_display_size=.025
    e.location=p
    return e
markers=[empty(name,gun,p) for name,p in [
    ("RightHandGrip",(0,.022,.023)),("LeftHandGrip",(.006,-.156,.016)),
    ("MuzzlePoint",(0,-.357,.059)),("BoreRear",(0,.10,.059)),("SightUp",(0,.1,.159))]]
def export(path,objects,animated=False):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,axis_forward='Z',axis_up='Y',
        apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,use_triangles=True,
        bake_anim=animated,bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=animated,bake_anim_simplify_factor=.1,path_mode='STRIP')
export(art/"Weapons/Scout_Recon_SMG.fbx",[gun]+markers)
# Socket axes are authored as points to survive FBX bone-axis conversion.
def on_driver(obj,p):
    obj.parent=rig
    obj.parent_type='BONE'
    obj.parent_bone="WeaponDriver"
    tail=bones["WeaponDriver"][1]
    basis=armdata.bones["WeaponDriver"].matrix_local.to_3x3()
    obj.matrix_basis=(Matrix.Translation(tail)@basis.to_4x4()).inverted()@Matrix.Translation(mount+V(p))
on_driver(gun,(0,0,0))
mounts=[]
for name,p in [("MountOrigin",(0,0,0)),("MountForward",(0,-.1,0)),("MountUp",(0,0,.1))]:
    e=empty(name,None,(0,0,0))
    on_driver(e,p)
    mounts.append(e)

def rotation(axis,angle):
    return Quaternion(V(axis),radians(angle))
def orient(yaw,pitch):
    return rotation((0,0,1),yaw)@rotation((1,0,0),pitch)
rest={b.name:b.matrix_local.copy() for b in armdata.bones}
def deform(n,point,q):
    return Matrix.Translation(point)@q.to_matrix().to_4x4()@Matrix.Translation(-bones[n][0])
def chain(n1,n2,n3,start,end,pole,tipq):
    a,b=bones[n1][0:2]
    c=bones[n2][1]
    v=(end-start).normalized()
    l1,l2=(b-a).length,(c-b).length
    d=max(abs(l1-l2)+.0001,min(l1+l2-.0001,(end-start).length))
    mid=(d*d+l1*l1-l2*l2)/(2*d)
    outward=(pole-v*v.dot(pole)).normalized()
    joint=start+v*mid+outward*sqrt(max(0,l1*l1-mid*mid))
    end=start+v*d
    return {n1:deform(n1,start,(b-a).rotation_difference(joint-start)),
            n2:deform(n2,joint,(c-b).rotation_difference(end-joint)),
            n3:deform(n3,end,tipq)}
lengths={"Idle":48,"Walk":24,"Run":16,"Aim":36,"Shoot":8,"Hit":13,"Death":34,
         "Pickup":22,"CarryIdle":40,"CarryWalk":26,"Drop":20}
rig.animation_data_create()
for name,length in lengths.items():
    action=bpy.data.actions.new(name)
    action.use_fake_user=True
    rig.animation_data.action=action
    previous={}
    for frame in range(1,length+2):
        t=(frame-1)/length
        phase=2*pi*t
        stride={"Walk":.139,"Run":.232,"CarryWalk":.12}.get(name,0)
        gait=bool(stride)
        sprint=name=="Run"
        hit=sin(pi*t)**2 if name=="Hit" else 0
        dead=t*t*(3-2*t) if name=="Death" else 0
        carry=1 if name in ["CarryIdle","CarryWalk"] else (t if name=="Pickup" else 1-t if name=="Drop" else 0)
        reach=sin(pi*t)**2 if name in ["Pickup","Drop"] else 0
        aimed=name in ["Aim","Shoot"]
        kick=(math.exp(-8*t)*sin(min(1,t/.20)*pi/2)*(1-t)) if name=="Shoot" else 0
        bob=.005*sin(phase) if not gait else .014*cos(2*phase)
        crouch=.009+(.043 if sprint else .019 if gait else 0)+reach*.172+dead*.16
        hip=V((.012*sin(phase) if gait else 0,0,.84+bob-crouch))
        pose={}
        pose["Hips"]=deform("Hips",hip,rotation((0,1,0),2*sin(phase) if gait else 0))
        for n,base,angle in [("Spine","Hips",(5 if sprint else 1)+reach*19-hit*8),
                             ("Chest","Spine",(8 if sprint else 2)+reach*12-hit*9-kick*3),
                             ("Head","Chest",-5 if sprint else -2-hit*7)]:
            local=deform(n,bones[n][0],orient((3*sin(phase) if gait else 0)+hit*10,angle))
            pose[n]=pose[base]@local
        gunq=orient((7 if aimed else 42)-(8 if sprint else 0),(-1 if aimed else 20)+(8 if sprint else 0)+2*sin(phase)-kick*8)
        gunpos=mount+V((.018 if aimed else .016,.03 if aimed else .022,.155 if aimed else .005*cos(phase)))
        gunpos+=V((0,.054*kick,.009*kick))
        gunpos=gunpos.lerp(V((-.145,.205,1.05)),carry)+V((-.28*sin(pi*carry),0,0))
        gunq=gunq.slerp(orient(0,-75),carry)
        wp=pose["Chest"]@deform("WeaponDriver",gunpos,gunq)
        pose["WeaponDriver"]=wp
        for s,side in [(-1,"R"),(1,"L")]:
            thigh,shin,boot=[p+"."+side for p in ["Thigh","Shin","Boot"]]
            frac=(t+(.5 if s==1 else 0))%1
            # A linear stance trajectory gives the review mover a matching root speed.
            y=stride*(4*frac-1) if frac<.5 else stride*cos(2*pi*(frac-.5))
            lift=0 if frac<.5 else sin(2*pi*(frac-.5))*(.114 if sprint else .069)
            ankle=bones[boot][0]+V((s*.006,y,lift))
            pose.update(chain(thigh,shin,boot,pose["Hips"]@bones[thigh][0],ankle,V((0,-1,0)),rotation((1,0,0),-15*lift/.12)))
            arm,fore,hand=[p+"."+side for p in ["Arm","Forearm","Hand"]]
            grip=V((0,.022,.023)) if s<0 else V((.006,-.156,.016))
            armed=pose["Chest"]@(mount+V((0,0,.03))+orient(42,20)@grip)
            target=wp@(mount+grip) if carry==0 else armed
            cargo=V((s*.17,-.218,1.018-.22*reach+bob))
            target=target.lerp(cargo,min(1,carry*3+reach))
            if dead and s>0:
                target=target.lerp(V((.38,.09,.91)),dead)
            pose.update(chain(arm,fore,hand,pose["Chest"]@bones[arm][0],target,V((s*.70,.56,-.72)),
                              rotation((1,0,0),-28 if s>0 else 8)))
        if dead:
            fall=max(0,(dead-.15)/.85)
            q=rotation((1,0,0),-83*fall)@rotation((0,1,0),14*fall)
            pivot=V((0,0,.63))
            global_fall=Matrix.Translation(pivot+V((.08*fall,.19*fall,-.415*fall)))@q.to_matrix().to_4x4()@Matrix.Translation(-pivot)
            pose={n:global_fall@m for n,m in pose.items()}
        for n in bones:
            parent=bones[n][2]
            local=rest[n].inverted()@(pose[parent].inverted() if parent else Matrix.Identity(4))@pose[n]@rest[n]
            loc,quat,_=local.decompose()
            if n in previous:
                quat.make_compatible(previous[n])
            previous[n]=quat.copy()
            pb=rig.pose.bones[n]
            pb.location=loc
            pb.rotation_quaternion=quat
            pb.keyframe_insert(data_path="rotation_quaternion",frame=frame,group=n)
            if n in ("Hips","WeaponDriver"):
                pb.keyframe_insert(data_path="location",frame=frame,group=n)
    print("Action",name,length)
rig.animation_data.action=bpy.data.actions["Idle"]
scene.frame_end=49
scene.frame_set(1)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.object.select_all(action="DESELECT")
rig.select_set(True)
bpy.context.view_layer.objects.active=rig
for area in bpy.context.screen.areas:
    if area.type=="VIEW_3D":
        area.spaces.active.region_3d.view_distance=2.6
        area.spaces.active.region_3d.view_location=V((0,0,.85))
        area.spaces.active.region_3d.view_rotation=V((-.5,1,-.22)).to_track_quat('-Z','Y')
        area.spaces.active.shading.color_type='TEXTURE'
        area.spaces.active.overlay.show_overlays=False
bpy.ops.wm.save_as_mainfile(filepath=str(source),compress=True)
export(art/"Models/Scout_Recon.fbx",[rig]+body+mounts,True)
print("Scout triangles",sum(len(f)-2 for p in pieces.values() for f in p[1]))



