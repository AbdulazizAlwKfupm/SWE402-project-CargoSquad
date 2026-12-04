"""Build the isolated Navy art from the approved recon armature and actions.
Run with Blender 5.3: blender -b -P ArtSource/Characters/Scripts/navy_soldier_review.py
All modelling coordinates are metres, facing -Y. The weapon mesh is in grip space.
"""
from pathlib import Path
from math import cos, sin, pi, radians
from collections import defaultdict
import random
import struct
import zlib
import bpy
from mathutils import Vector, Matrix, Euler

root = Path(__file__).resolve().parents[3]
source = root / 'ArtSource/Characters/Survivors/NavySoldier/Blender'
art = root / 'CargoSquad/Assets/_CargoSquad/Characters/Survivors/NavySoldier'
bpy.ops.wm.open_mainfile(filepath=str(source.parents[1]/'Scout/Blender/Scout_Recon.blend'))
scene = bpy.context.scene
rig = bpy.data.objects['ReconRig']
rig.data.name = 'Navy field skeleton'
for key in ('scout_refinements','scout_final_motion'):
    if key in rig: del rig[key]
gun = bpy.data.objects['ScoutWeapon']
gun.name = 'NavyServiceRifle'
for obj in list(rig.children):
    if obj.type == 'MESH' and obj != gun:
        bpy.data.objects.remove(obj, do_unlink=True)

# Each 32px tile has a small, hand-selected range of fabric or hard-surface wear.
palette = dict(black='22222b', fabric='34394e', navy='474d65', plate='63677b',
               edge='96949b', strap='705f48', khaki='9a7e55', ochre='c6a168',
               orange='ee872c', skin='c68e69', ivory='e3d6b8', glass='293746',
               gleam='7895ab', rubber='302e34', brass='b18c57', badge='4b526a')
colors = list(palette)
rng = random.Random(6802)
tiles = []
for name in colors:
    base = tuple(bytes.fromhex(palette[name]))
    tile = [[base for _ in range(32)] for _ in range(32)]
    for k in range(95):
        x,y = rng.randrange(32),rng.randrange(32)
        shade = rng.choice((.83,.89,.95,1.08,1.14))
        if name=='skin': shade=(1+shade)/2
        ink = tuple(min(255,round(v*shade)) for v in base)
        for u in range(rng.choice((1,2,3,4))):
            tile[y][(x+u)%32]=ink
            if u==1 and k%4==0: tile[(y+1)%32][(x+u)%32]=ink
    tiles.append(tile)
# Paint the quartermaster's fouled-anchor patch, with a stitched rim.
badge=tiles[-1]
for y in range(2,30):
    for x in range(2,30):
        if (x in (2,29) or y in (2,29)) and (x+y)%4<3: badge[y][x]=(167,154,134)
pattern=['.....###.....','....#...#....','....#...#....','.....###.....','......#......','...#######...','......#......','......#......','.#....#....#.','###...#...###','.##...#...##.','..##..#..##..','...#######...','.....###.....']
for row,line in enumerate(pattern):
    for col,mark in enumerate(line):
        if mark=='#':
            for dy in (0,1):
                for dx in (0,1): badge[29-row*2-dy][3+col*2+dx]=(233,224,204)
rows = [b'\0'+bytes(v for x in range(128) for v in tiles[(y//32)*4+x//32][y%32][x%32]) for y in reversed(range(128))]
def chunk(key,data):
    return struct.pack('>I',len(data))+key+data+struct.pack('>I',zlib.crc32(key+data))
atlas=art/'Materials/Navy_DockAtlas.png'
atlas.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',128,128,8,2,0,0,0))+chunk(b'IDAT',zlib.compress(b''.join(rows)))+chunk(b'IEND',b''))
mat=bpy.data.materials.new('Navy_DockAtlas')
mat.use_nodes=True
tex=mat.node_tree.nodes.new('ShaderNodeTexImage')
tex.image=bpy.data.images.load(str(atlas))
tex.image.pack()
tex.interpolation='Closest'
shader=mat.node_tree.nodes.get('Principled BSDF')
mat.node_tree.links.new(tex.outputs['Color'],shader.inputs['Base Color'])
shader.inputs['Roughness'].default_value=.83

V=Vector
parts=defaultdict(lambda:([],[],[],[]))
section='Plate carrier'
joint='Chest'
def poly(vertices,faces,color):
    points,polygons,uvs,weights=parts[section]
    vs=list(map(V,vertices))
    offset=len(points)
    points.extend(vs)
    weights.extend([joint]*len(vs))
    tile=colors.index(color)
    for f in faces:
        polygons.append([i+offset for i in f])
        p=[vs[i] for i in f]
        normal=(p[1]-p[0]).cross(p[2]-p[0])
        a,b=[(1,2),(0,2),(0,1)][max(range(3),key=lambda k:abs(normal[k]))]
        mins=[min(v[k] for v in p) for k in (a,b)]
        span=max(max(v[k] for v in p)-m for k,m in zip((a,b),mins))
        scale=min(160,29/max(.0001,span))
        dx,dy=[rng.uniform(1,max(1,30-span*scale)) for _ in range(2)]
        coords=[(dx+(v[a]-mins[0])*scale,dy+(v[b]-mins[1])*scale) for v in p]
        uvs.extend([((tile%4*32+x)/128,(tile//4*32+y)/128) for x,y in coords])
def anchor_patch(center, side):
    # Wrap the embroidery over the actual faceted pauldron, including its sloping crown.
    # Both halves share the outside ridge and follow the same ten-sided ring profile.
    rows=[(-.042,.0923,.1061),(-.038,.093,.108),(.026,.100,.110),(.066,.0777,.0849)]
    verts=[]; texcoords=[]
    for height,rx,ry in rows:
        for u in (0,.5,1):
            lateral=(u-.5)*.092
            outer=rx*(1-(1-cos(2*pi/10))*abs(lateral)/(ry*sin(2*pi/10)))
            verts.append(center+V((side*(outer+.0018),side*lateral,height)))
            texcoords.append((u,(height+.042)/.108))
    faces=[(3*j+i,3*j+i+1,3*j+i+4,3*j+i+3) for j in range(len(rows)-1) for i in (0,1)]
    return verts,faces,texcoords

def rings(rows,color):
    n=len(rows[0])
    fs=[list(reversed(range(n)))]
    for j in range(len(rows)-1):
        for i in range(n):
            k=(i+1)%n
            fs.append((j*n+i,j*n+k,(j+1)*n+k,(j+1)*n+i))
    fs.append(list(range((len(rows)-1)*n,len(rows)*n)))
    poly([p for row in rows for p in row],fs,color)
def hull(rows,color,n=12):
    rings([[(x+rx*sin(2*pi*(i+.5)/n),y-ry*cos(2*pi*(i+.5)/n),z) for i in range(n)] for z,rx,ry,x,y in rows],color)
def box(c,size,color,angles=(0,0,0),cut=.18):
    x,y,z=(k*.5 for k in size)
    d=min(x,y)*cut
    face=[(-x+d,-y),(x-d,-y),(x,-y+d),(x,y-d),(x-d,y),(-x+d,y),(-x,y-d),(-x,-y+d)]
    rot=Euler(tuple(radians(v) for v in angles)).to_matrix()
    rings([[V(c)+rot@V((a*s,b*s,h)) for a,b in face] for h,s in [(-z,.90),(-z+min(z*.4,d),1),(z-min(z*.4,d),1),(z,.9)]],color)
def pipe(a,b,r1,r2,color,n=8):
    a,b=V(a),V(b)
    axis=(b-a).normalized()
    u=axis.cross(V((0,1,0)) if abs(axis.y)<.85 else V((1,0,0))).normalized()
    v=axis.cross(u)
    rings([[c+r*(u*cos(2*pi*i/n)+v*sin(2*pi*i/n)) for i in range(n)] for c,r in ((a,r1),(b,r2))],color)
def tab(c,w,h,front=1):
    x,y,z=c
    box(c,(w,.058,h),'strap',cut=.42)
    box((x,y-front*.031,z+h*.2),(w*1.03,.017,h*.47),'khaki')
    box((x,y-front*.042,z+.002),(w*.20,.009,h*.22),'brass')
def stitch(x,y,z,num):
    for i in range(num): box((x+i*.015,y,z),(.008,.003,.003),'ochre')
def limb(bone,t):
    b=rig.data.bones[bone]
    return b.head_local.lerp(b.tail_local,t)

joint='Spine'
hull([(.867,.142,.107,0,.008),(.922,.161,.117,0,0),(1.049,.158,.113,0,0),(1.15,.18,.123,0,0)],'fabric')
joint='Chest'
hull([(1.045,.156,.111,0,0),(1.12,.187,.132,0,0),(1.245,.203,.136,0,.002),(1.303,.190,.121,0,.003),(1.348,.10,.081,0,0)],'navy')
hull([(1.071,.163,.128,0,0),(1.116,.185,.146,0,-.003),(1.235,.197,.144,0,0),(1.282,.15,.131,0,.003)],'black')
box((0,-.130,1.199),(.278,.045,.148),'plate',(4,0,0),.55)
for s in (-1,1):
    pipe((s*.112,-.138,1.237),(s*.142,-.076,1.32),.026,.033,'strap')
    box((s*.128,-.116,1.275),(.05,.029,.025),'brass',(15,s*12,0))
for i in range(4):
    x=(i-1.5)*.062
    tab((x,-.145,1.133),.055,.113)
    pipe((x,-.16,1.179),(x,-.16,1.223),.019,.018,'brass')
    pipe((x,-.16,1.211),(x,-.16,1.229),.019,.016,'orange' if i%2==0 else 'black')
box((0,-.145,1.248),(.085,.012,.018),'black')
box((-.019,-.153,1.248),(.027,.004,.009),'ivory')
joint='Hips'
hull([(.887,.159,.113,0,0),(.94,.159,.117,0,0)],'strap')
box((0,-.121,.92),(.073,.022,.039),'brass')
for s in (-1,1): tab((s*.126,-.086,.902),.063,.091)
joint='Head'
section='Helmet and respirator'
hull([(1.326,.084,.08,0,0),(1.38,.108,.095,0,0),(1.455,.105,.103,0,0)],'rubber')
hull([(1.39,.083,.102,0,-.007),(1.442,.112,.121,0,-.008),(1.515,.124,.132,0,-.003),(1.575,.122,.129,0,0),(1.637,.10,.11,0,0)],'skin')
for s in (-1,1):
    box((s*.051,-.128,1.536),(.062,.014,.013),'strap',(0,s*7,s*12))
    box((s*.052,-.132,1.52),(.05,.011,.012),'ivory',(0,s*4,s*12))
    box((s*.044,-.138,1.52),(.016,.009,.017),'black')
# Angled cheek panels leave a narrow band of skin visible under the brim.
hull([(1.365,.075,.084,0,-.026),(1.397,.111,.116,0,-.021),(1.452,.125,.132,0,-.016),(1.48,.124,.129,0,-.014)],'black')
box((0,-.139,1.443),(.127,.037,.075),'navy',(-9,0,0),.52)
for s in (-1,1):
    box((s*.086,-.112,1.451),(.062,.036,.085),'plate',(-10,s*14,s*28),.45)
for z in (1.428,1.441,1.454):
    box((0,-.16,z),(.059,.005,.004),'black')
hull([(1.544,.142,.147,0,.008),(1.565,.153,.158,0,.006),(1.62,.154,.153,0,.007),(1.682,.141,.14,0,.014),(1.724,.103,.117,0,.018),(1.751,.054,.073,0,.02)],'navy',14)
hull([(1.551,.152,.162,0,0),(1.566,.161,.166,0,0),(1.58,.157,.164,0,0)],'black',14)
hull([(1.58,.153,.157,0,.006),(1.608,.157,.158,0,.008)],'strap',14)
# Segmented longitudinal high-visibility tape follows the helmet crown.
for y,z,sz,ang in [(-.111,1.686,.087,48),(-.042,1.736,.069,22),(.022,1.751,.066,0),(.084,1.738,.069,-23),(.137,1.698,.065,-53)]:
    box((-.041,y,z),(.022,sz,.008),'orange',(ang,0,0))
for s in (-1,1):
    x=s*.073
    box((x,-.144,1.611),(.121,.048,.068),'black',(-10,0,s*12),.46)
    box((x,-.17,1.612),(.097,.019,.046),'edge',(-10,0,s*12),.55)
    box((x,-.18,1.613),(.079,.012,.033),'glass',(-10,0,s*12),.55)
    box((x-s*.02,-.187,1.619),(.027,.004,.006),'gleam',(-10,0,s*12))
    pipe((s*.126,.004,1.522),(s*.149,.004,1.522),.078,.075,'black',10)
    pipe((s*.147,.004,1.522),(s*.158,.004,1.522),.065,.06,'khaki',10)
    box((s*.162,.004,1.521),(.012,.069,.07),'navy',cut=.55)
    box((s*.168,-.006,1.535),(.004,.024,.009),'orange')
    for y in (-.046,.047): pipe((s*.152,y,1.51),(s*.158,y,1.51),.006,.006,'edge',6)
box((0,-.15,1.613),(.037,.033,.027),'rubber')
section='Cargo frame and radio'
joint='Chest'
box((0,.158,1.164),(.274,.131,.337),'black',(2,0,0),.52)
box((0,.179,1.176),(.255,.124,.307),'strap',(2,0,0),.45)
box((0,.245,1.177),(.222,.03,.184),'navy',cut=.60)
box((0,.251,1.302),(.246,.044,.051),'khaki',cut=.36)
tab((0,.24,1.043),.172,.077,-1)
for s in (-1,1):
    box((s*.093,.251,1.168),(.029,.02,.25),'khaki')
    box((s*.093,.266,1.216),(.044,.012,.041),'black')
    box((s*.093,.274,1.215),(.025,.006,.018),'brass')
    pipe((s*.099,.172,1.318),(s*.09,.17,1.377),.014,.014,'black')
pipe((-.09,.17,1.377),(.09,.17,1.377),.014,.014,'khaki')
for x in (-.045,.002,.049):
    box((x,.263,1.154),(.024,.005,.075),'orange',(0,31,0))
box((.142,.158,1.203),(.059,.072,.148),'black')
pipe((.144,.161,1.266),(.15,.164,1.439),.006,.003,'black')
for z in (1.228,1.214,1.2): box((.176,.158,z),(.006,.043,.006),'edge')
for s,side in ((-1,'R'),(1,'L')):
    section='Sleeves and gauntlets'
    joint='Arm.'+side
    a=lambda t: limb(joint,t)
    pipe(a(-.02),a(.77),.091,.066,'navy',10)
    pipe(a(.63),a(.78),.072,.07,'fabric',10)
    pipe(a(.77),a(1.01),.062,.056,'navy',10)
    c=a(.19)
    hull([(c.z-.079,.086,.089,c.x,c.y),(c.z-.038,.093,.108,c.x,c.y),(c.z+.026,.10,.11,c.x,c.y),(c.z+.069,.076,.083,c.x,c.y)],'plate',10)
    hull([(c.z-.076,.088,.093,c.x,c.y),(c.z-.06,.093,.098,c.x,c.y)],'orange',10)
    verts,faces,patch_uv=anchor_patch(c,s)
    poly(verts,faces,'badge')
    # Atlas tile 15 is reserved for insignia. Keep a half-pixel gutter at each edge.
    uv=parts[section][2]
    uv[-sum(map(len,faces)):]=[((96+.5+31*patch_uv[i][0])/128,
                                (96+.5+31*patch_uv[i][1])/128) for f in faces for i in f]
    joint='Forearm.'+side
    pipe(a(-.035),a(.24),.062,.057,'rubber',10)
    pipe(a(.20),a(.59),.057,.05,'skin',10)
    pipe(a(.53),a(1.06),.063,.048,'strap',10)
    for t in (.58,.85): pipe(a(t),a(t+.055),.062 if t<.7 else .055,.061 if t<.7 else .054,'black',10)
    box(a(.72)+V((s*.042,-.011,0)),(.036,.074,.095),'plate',(0,s*9,0),.45)
    joint='Hand.'+side
    c=a(.45)
    box(c,(.082,.087,.105),'rubber',(0,s*8,0),.55)
    for j in range(3): box(c+V((s*.018,-.032,.026-.023*j)),(.054,.035,.017),'khaki',(0,s*8,0))
    section='Trousers and deck boots'
    joint='Thigh.'+side
    pipe(a(-.04),a(.47),.104,.09,'fabric',12)
    pipe(a(.47),a(1.02),.091,.068,'navy',12)
    for t in (.41,.62):
        pipe(a(t),a(t+.065),.097 if t<.5 else .088,.093 if t<.5 else .085,'strap',10)
    c=a(.51)
    box(c+V((s*.074,-.02,0)),(.055,.103,.133),'khaki',(0,s*7,0),.4)
    box(c+V((s*.105,-.023,.019)),(.009,.083,.047),'strap')
    joint='Shin.'+side
    pipe(a(-.07),a(.51),.082,.072,'fabric',12)
    pipe(a(.48),a(.98),.073,.055,'navy',12)
    c=a(.035)
    box(c+V((0,-.068,0)),(.135,.061,.144),'black',(-9,0,0),.7)
    box(c+V((0,-.096,.006)),(.112,.027,.11),'plate',(-9,0,0),.7)
    for dx in (-.043,.043): box(c+V((dx,-.111,.024)),(.011,.009,.013),'khaki')
    c=a(.56)
    box(c+V((0,-.052,0)),(.105,.038,.167),'plate',(9,0,0),.60)
    for dx in (-.023,.013): box(c+V((dx,-.075,-.045)),(.014,.005,.036),'orange',(9,29,0))
    pipe(a(.7),a(1.06),.064,.054,'rubber',10)
    joint='Boot.'+side
    x=rig.data.bones[joint].head_local.x
    hull([(0,.061,.102,x,-.043),(.023,.064,.11,x,-.047),(.031,.065,.111,x,-.047)],'rubber',12)
    hull([(.023,.063,.107,x,-.046),(.056,.062,.106,x,-.048),(.079,.058,.10,x,-.041),(.11,.055,.077,x,-.017),(.145,.054,.054,x,.002)],'strap',12)
    hull([(.032,.057,.046,x,-.105),(.053,.059,.049,x,-.101),(.069,.05,.043,x,-.096)],'plate',10)
    for j in range(3): box((x,-.078+.013*j,.085+.012*j),(.081,.016,.008),'khaki',(22,0,(-1)**j*8))
    for dx in (-.045,.045): box((x+dx,-.059,.044),(.013,.026,.014),'brass')

section='Service rifle'
joint=None
box((0,-.064,.052),(.056,.228,.072),'plate',cut=.45)
box((0,-.087,.089),(.055,.25,.026),'black')
box((0,.077,.064),(.038,.115,.031),'plate',(-4,0,0))
box((0,.133,.049),(.052,.109,.065),'navy',(-6,0,0),.45)
box((0,.185,.043),(.056,.017,.08),'rubber',(-6,0,0))
box((0,.007,-.012),(.043,.046,.092),'black',(-13,0,0))
for j in range(3):
    box((0,-.064+j*.007,-.004-j*.038),(.047,.06,.046),'plate',(-5-j*7,0,0))
for x in (-.026,.026):
    box((x,-.064,-.039),(.004,.009,.069),'black',(-15,0,0))
box((0,-.241,.059),(.064,.163,.071),'black',cut=.55)
for y in (-.181,-.206,-.231,-.256,-.281,-.306):
    box((0,y,.055),(.069,.013,.057),'navy',cut=.60)
for y in (-.238,-.27):
    box((.036,y,.06),(.005,.017,.015),'orange')
    box((-.036,y,.06),(.005,.017,.015),'orange')
pipe((0,-.316,.059),(0,-.403,.059),.017,.014,'plate',10)
pipe((0,-.397,.059),(0,-.446,.059),.022,.021,'black',10)
pipe((0,-.446,.059),(0,-.447,.059),.011,.011,'rubber',10)
box((0,-.081,.112),(.036,.064,.024),'strap')
pipe((0,-.027,.137),(0,-.133,.137),.026,.025,'black',10)
pipe((0,-.133,.137),(0,-.136,.137),.019,.019,'gleam',10)
bpy.data.objects['MuzzlePoint'].location=(0,-.448,.059)

body=[]
for name,(pts,faces,uvs,weights) in parts.items():
    data=bpy.data.meshes.new(name)
    data.from_pydata(pts,[],faces)
    data.update()
    data.uv_layers.new(name='Dock atlas').data.foreach_set('uv',[v for pair in uvs for v in pair])
    data.materials.append(mat)
    if name=='Service rifle':
        gun.data=data
        continue
    obj=bpy.data.objects.new(name,data)
    scene.collection.objects.link(obj)
    obj.parent=rig
    for bone in sorted(set(weights)):
        obj.vertex_groups.new(name=bone).add([i for i,w in enumerate(weights) if w==bone],1,'REPLACE')
    obj.modifiers.new('Navy skin','ARMATURE').object=rig
    body.append(obj)
# The animation bindings share the recon skeleton. Navy's extra height is in the helmet;
# the boot pivots, grip points, and back latch stay compatible with the transfer animation.
rig.animation_data.action=bpy.data.actions['Idle']
scene.frame_set(1)
bpy.ops.outliner.orphans_purge(do_recursive=True)
bpy.context.preferences.filepaths.save_version=0
import runpy
runpy.run_path(str(Path(__file__).with_name('refine_navy_soldier_mesh.py')))['fit']()
bpy.ops.wm.save_as_mainfile(filepath=str(source/'NavySoldier_Review.blend'),compress=True)
def export(name,objects,animate=False):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects: obj.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.export_scene.fbx(filepath=str(art/('Models' if animate else 'Weapons')/name),use_selection=True,axis_forward='Z',axis_up='Y',
        apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,use_triangles=True,bake_anim=animate,
        bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=animate,
        bake_anim_simplify_factor=.05,path_mode='STRIP')
gun.parent=None
gun.matrix_world=Matrix.Identity(4)
export('NavyServiceRifle.fbx',[gun,*gun.children])
export('NavySoldier_Review.fbx',[rig,*rig.children],True)
print('Navy meshes',len(parts),'triangles',sum(len(f)-2 for p in parts.values() for f in p[1]),'actions',len(bpy.data.actions))
