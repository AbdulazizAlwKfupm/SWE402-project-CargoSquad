"""Create the isolated Field Medic from the project's Medic kit and approved Scout skeleton.
Run with Blender 5.3 in background mode, passing this file with -P.
"""
from collections import defaultdict
from math import cos, pi, sin
from pathlib import Path
import random
import struct
import zlib

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

ROOT=Path(__file__).resolve().parents[3]
SOURCE=ROOT/'ArtSource/Characters/Survivors/Medic/Blender'
ART=ROOT/'CargoSquad/Assets/_CargoSquad/Characters/Survivors/Medic'
V=Vector
palette=dict(ink='24262e', fatigues='424452', fold='303643', leather='70573f',
             harness='ad885b', brass='c4a575', steel='818086', casing='525463',
             ivory='e3d5b8', sand='baa37c', teal='187a77', light='46eddf',
             patch='b04d3b', skin='c78d68', linen='f0e3d4', lens='193a43',
             helmetID='eee6cb', kitID='e5d5bf', pulse='19353a', charge='29333e')
names=list(palette)
rng=random.Random(40283)
tiles=[]
for name,hexcode in palette.items():
    base=bytes.fromhex(hexcode)
    pixels=[[base for _ in range(32)] for _ in range(32)]
    for k in range(130):
        x,y=rng.randrange(32),rng.randrange(32)
        gain=rng.choice((.8,.87,.92,1.06,1.12))
        if name in ('light','skin'):gain=(gain+1)/2
        rgb=bytes(min(255,int(v*gain)) for v in base)
        for dx in range(rng.choice((1,2,2,3,4))):
            pixels[y][(x+dx)%32]=rgb
    tiles.append(pixels)
def stamp(tile,x,y,w,h,color):
    p=tiles[names.index(tile)]
    for row in range(y,y+h):
        for col in range(x,x+w):
            p[row][col]=bytes.fromhex(palette[color])
for key,ink in [('helmetID','teal'),('kitID','patch')]:
    stamp(key,12,5,8,22,ink);stamp(key,5,12,22,8,ink)
    for x in (2,28):
        for y in (2,28): stamp(key,x,y,2,2,'harness')
for x,y in enumerate([15]*6+[16,19,21,17,11,6,10,16,23,26,20,15]+[15]*8):
    stamp('pulse',3+x,y,2,2,'light')
for row in range(20):
    lo=13+(row//3) if row<10 else 7+(row-10)//2
    stamp('charge',lo,5+row,8 if row<10 else 10,1,'light')
# Each UV island stays inside one tile; the backing rows pad the atlas to a power of two.
for _ in range(32-len(tiles)):tiles.append(tiles[0])
def chunk(k,d):
    return struct.pack('>I',len(d))+k+d+struct.pack('>I',zlib.crc32(k+d))
data=b''.join(b'\0'+b''.join(tiles[y//32*8+x//32][y%32][x%32] for x in range(256)) for y in reversed(range(128)))
atlas=ART/'Materials/FieldMedic_Atlas.png'
atlas.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',256,128,8,2,0,0,0))+chunk(b'IDAT',zlib.compress(data))+chunk(b'IEND',b''))

# Collect only usable game geometry from the earlier unrigged design. Joint-local source
# vertices remain in the authored rest pose even when the mannequin is posed.
bpy.ops.wm.open_mainfile(filepath=str(SOURCE/'Medic_Redesign_v1.blend'))
kit={}
for obj in list(bpy.context.scene.objects):
    if obj.type!='MESH' or 'joint' not in obj:continue
    label=obj.name.removeprefix('MR1_')
    if not label.startswith(('Trouser','ShinCloth','ThighGear','KneeGuard','Boot','DropPouch','ThighPouch',
                             'HipCloth','Belt','Jacket','Sleeve','ForearmCloth','ForearmGuard','Glove','StunDevice')):continue
    obj.modifiers.clear()
    # Collapse the rounded bevels from the high-resolution kit before generating the UVs.
    mod=obj.modifiers.new('Low polygon silhouette','DECIMATE')
    mod.ratio=.35 if len(obj.data.vertices)>600 else .65
    ev=obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    mesh=ev.data
    kit[label]=(obj['joint'],V(obj.parent['rest']),
                [obj.matrix_basis@v.co for v in mesh.vertices],
                [(tuple(f.vertices),mesh.materials[f.material_index].name.removeprefix('MR1_')) for f in mesh.polygons])

bpy.ops.wm.open_mainfile(filepath=str(SOURCE.parents[1]/'Scout/Blender/Scout_Recon.blend'))
rig=bpy.data.objects['ReconRig']
rig.data.name='Field Medic skeleton'
for key in ('scout_refinements','scout_final_motion'):
    if key in rig:del rig[key]
gun=bpy.data.objects['ScoutWeapon']
gun.name='MedicStunDevice'
for obj in list(rig.children):
    if obj.type=='MESH' and obj!=gun:bpy.data.objects.remove(obj,do_unlink=True)
material=bpy.data.materials.new('FieldMedic_Atlas')
material.use_nodes=True
tex=material.node_tree.nodes.new('ShaderNodeTexImage')
tex.image=bpy.data.images.load(str(atlas))
tex.image.pack()
tex.interpolation='Closest'
shader=material.node_tree.nodes.get('Principled BSDF')
material.node_tree.links.new(tex.outputs['Color'],shader.inputs['Base Color'])
shader.inputs['Roughness'].default_value=.84

parts=defaultdict(lambda:([],[],[],[]))
section='Field uniform'
bone='Chest'
def poly(points,faces,colors,full=False):
    vs,fs,uvs,weights=parts[section]
    start=len(vs)
    points=list(map(V,points));vs.extend(points);weights.extend([bone]*len(points))
    for i,f in enumerate(faces):
        col=colors if isinstance(colors,str) else colors[i]
        tile=names.index(col)
        p=[points[j] for j in f]
        fs.append([start+j for j in f])
        n=(p[1]-p[0]).cross(p[2]-p[0])
        a,b=[(1,2),(0,2),(0,1)][max(range(3),key=lambda j:abs(n[j]))]
        x=min(v[a] for v in p);y=min(v[b] for v in p)
        scale=min(146,27/max(.001,max(max(v[a]-x,v[b]-y) for v in p)))
        du,dv=rng.uniform(1,3),rng.uniform(1,3)
        coords=[(.5,.5),(31.5,.5),(31.5,31.5),(.5,31.5)] if full else [(du+(v[a]-x)*scale,dv+(v[b]-y)*scale) for v in p]
        uvs.extend([((32*(tile%8)+u)/256,(32*(tile//8)+v)/128) for u,v in coords])
def rings(rows,color):
    n=len(rows[0])
    faces=[tuple(reversed(range(n)))]
    for j in range(len(rows)-1):
        for i in range(n):
            k=(i+1)%n
            faces.append((j*n+i,j*n+k,(j+1)*n+k,(j+1)*n+i))
    faces.append(tuple(range((len(rows)-1)*n,len(rows)*n)))
    poly([v for row in rows for v in row],faces,color)
def box(loc,size,color,bevel=.25):
    a,b,h=[v*.5 for v in size];d=min(a,b)*bevel
    outline=[(-a+d,-b),(a-d,-b),(a,-b+d),(a,b-d),(a-d,b),(-a+d,b),(-a,b-d),(-a,-b+d)]
    rings([[V(loc)+V((x*s,y*s,z)) for x,y in outline] for z,s in [(-h,.9),(-h+min(d,h*.3),1),(h-min(d,h*.3),1),(h,.9)]],color)
def shell(rows,color,n=12):
    rings([[(x+rx*sin(2*pi*(i+.5)/n),y-ry*cos(2*pi*(i+.5)/n),z) for i in range(n)] for z,rx,ry,x,y in rows],color)
def tube(a,b,r1,r2,color,n=8):
    a,b=V(a),V(b);axis=(b-a).normalized()
    u=axis.cross(V((0,1,0)) if abs(axis.y)<.9 else V((1,0,0))).normalized()
    v=axis.cross(u)
    rings([[c+r*(u*cos(2*pi*i/n)+v*sin(2*pi*i/n)) for i in range(n)] for c,r in ((a,r1),(b,r2))],color)
def panel(center,right,up,tile):
    o,u,v=V(center),V(right),V(up)
    poly([o-u-v,o+u-v,o+u+v,o-u+v],[(0,1,2,3)],tile,True)
def fitted_patch(shell_start,center,right,up,outward,tile):
    # Project the stitching onto the shell facets so a raised marking follows the
    # crown/pauldron from every view. Subdivide only the small printed patch.
    vs,fs,uvs,_=parts[section]
    surface=BVHTree.FromPolygons(vs,fs[shell_start:])
    points=[]; squares=[]; texcoords=[]
    for j in range(7):
        for i in range(9):
            u=i/8;v=j/6
            origin=V(center)+V(right)*(u*2-1)+V(up)*(v*2-1)+V(outward)*.2
            hit,_,_,_=surface.ray_cast(origin,-V(outward))
            if hit is None:raise ValueError('Patch exceeds shell silhouette')
            points.append(hit+V(outward)*.0028)
            texcoords.append((u,v))
    for j in range(6):
        for i in range(8):
            a=j*9+i
            squares.append((a,a+1,a+10,a+9))
    poly(points,squares,tile)
    index=names.index(tile)
    uvs[-4*len(squares):]=[((32*(index%8)+.5+31*texcoords[i][0])/256,
                            (32*(index//8)+.5+31*texcoords[i][1])/128) for f in squares for i in f]
def interp(z,keys):
    for (a,b),(c,d) in zip(keys,keys[1:]):
        if z<=c:return b+(d-b)*(z-a)/(c-a)
    (a,b),(c,d)=keys[-2:]
    return d+(d-b)*(z-c)/(c-a)

swatches={'UniformOlive':'fatigues','ClothCharcoal':'fold','VestOlive':'leather','WebbingTan':'harness',
          'CanvasSage':'harness','BareSteel':'steel','BootLeather':'leather','Rubber':'ink','Glove':'fold',
          'CanvasOffWhite':'sand','ArmorOffWhite':'ivory','DarkSteel':'casing','EnergyCyan':'light',
          'RedPolymer':'patch','PaintTeal':'teal','WebbingTeal':'teal','ContainerYellow':'brass'}
for label,(joint,origin,vertices,faces) in kit.items():
    key,_,side=joint.partition('_')
    suffix='.'+side if side else ''
    bone=dict(PELVIS='Hips',CHEST='Chest',UARM='Arm',FARM='Forearm',HAND='Hand',THIGH='Thigh',
              SHIN='Shin',FOOT='Boot',GUN='WeaponDriver')[key]+suffix
    section=('Electrical stun device' if key=='GUN' else 'Gloves and sleeves' if key in ('UARM','FARM','HAND') else
             'Trousers and rescue boots' if key in ('THIGH','SHIN','FOOT','PELVIS') else 'Field uniform')
    posed=[]
    b=rig.data.bones[bone]
    sign=1 if side=='L' else -1
    for p in vertices:
        d=p-origin
        if key=='GUN':
            q=V((d.x*1.23,d.y,d.z))
        elif key in ('UARM','FARM','HAND'):
            length={'UARM':.29,'FARM':.265,'HAND':.183}[key]
            t=-d.z/length
            q=b.head_local+(b.tail_local-b.head_local)*t+V((d.x*.83,d.y*(.64 if key=='HAND' else .8),0))
            if key=='FARM':q+=V((sign*(.012+.012*sin(pi*max(0,min(1,t)))),-.013,0))
            if key=='HAND':
                q+=V((0,-.015,.003))
                if side=='L':
                    q=b.head_local+Matrix.Rotation(-pi*.55,3,'X')@(q-b.head_local)+V((.010,0,0))
        elif key in ('THIGH','SHIN','FOOT'):
            z=interp(p.z,[(0,0),(.09,.118),(.50,.493),(.94,.86),(1.04,.943)])
            cx=interp(z,[(.118,.102),(.493,.095),(.86,.082)]) if key!='FOOT' else .102
            cy=interp(z,[(.118,.01),(.493,-.024),(.86,.005)]) if key!='FOOT' else 0
            q=V((sign*cx+d.x*.82,cy+p.y*(.75 if p.y<0 else .57) if key=='FOOT' else cy+p.y*.83,z))
        else:
            q=V((p.x*.85,p.y*(.69 if p.y<0 else .80),
                 interp(p.z,[(.84,.782),(.97,.909),(1.17,1.073),(1.47,1.292),(1.59,1.364)])))
        posed.append(q)
    poly(posed,[f for f,m in faces],['fold' if label.startswith('ThighGear') and m=='CanvasOffWhite' else swatches[m] for f,m in faces])
# Responder's chest harness, tilted ECG display and folded teal neck gaiter.
section='Field uniform'
bone='Chest'
shell([(1.055,.14,.106,0,0),(1.13,.166,.117,0,-.002),(1.245,.175,.113,0,.002),(1.29,.146,.099,0,0)],'leather')
for s in (-1,1):
    tube((s*.113,-.095,1.18),(s*.134,-.073,1.289),.022,.024,'harness')
    tube((s*.134,-.073,1.289),(s*.122,.065,1.294),.023,.021,'harness')
    box((s*.126,-.095,1.256),(.048,.021,.037),'brass')
    box((s*.126,-.106,1.256),(.026,.006,.018),'ink')
box((.024,-.111,1.199),(.130,.036,.087),'harness')
box((.024,-.134,1.201),(.111,.02,.065),'ink')
panel((.024,-.147,1.202),(.048,0,0),(0,.001,.025),'pulse')
for x in (-.072,.013,.098):
    box((x,-.095,1.091),(.063,.041,.068),'harness')
    box((x,-.12,1.107),(.065,.014,.022),'sand')
shell([(1.29,.104,.091,0,-.01),(1.316,.125,.108,0,-.011),(1.355,.115,.099,0,-.008),(1.383,.09,.085,0,0)],'teal')
shell([(1.31,.122,.106,0,-.012),(1.32,.128,.111,0,-.012)],'lens')
section='Visor and rescue helmet'
bone='Head'
shell([(1.355,.08,.077,0,0),(1.41,.106,.102,0,0),(1.49,.114,.118,0,-.003),(1.57,.104,.111,0,0)],'fold')
shell([(1.449,.095,.103,0,-.014),(1.481,.110,.123,0,-.009),(1.54,.115,.124,0,-.006),(1.574,.10,.107,0,0)],'skin')
for s in (-1,1):
    box((s*.049,-.126,1.507),(.06,.014,.012),'leather')
    box((s*.045,-.13,1.492),(.042,.014,.012),'linen')
    box((s*.04,-.137,1.493),(.013,.008,.016),'ink')
shell([(1.372,.069,.08,0,-.017),(1.398,.091,.112,0,-.018),(1.435,.108,.125,0,-.012),(1.463,.103,.122,0,-.009)],'casing')
box((0,-.134,1.421),(.086,.037,.054),'ink',.6)
for x in (-.027,-.010,.01,.027):box((x,-.154,1.424),(.006,.006,.026),'steel')
for s in (-1,1):
    tube((s*.078,-.082,1.411),(s*.106,-.104,1.41),.031,.029,'steel')
    tube((s*.104,-.104,1.41),(s*.111,-.11,1.41),.025,.024,'fold')
# Broad faceted ivory shell and shallow sand peak leave the eyes visible at oblique angles.
crown_start=len(parts[section][1])
shell([(1.525,.134,.136,0,.008),(1.548,.143,.145,0,.009),(1.597,.144,.143,0,.014),(1.645,.128,.132,0,.016),(1.684,.089,.095,0,.018),(1.704,.045,.053,0,.017)],'ivory',14)
shell([(1.517,.134,.142,0,.003),(1.537,.147,.155,0,0),(1.553,.145,.147,0,.003)],'harness',14)
shell([(1.538,.146,.153,0,.003),(1.545,.148,.153,0,.003)],'leather',14)
# This sloping forehead plate joins the crown and is legible from above.
fitted_patch(crown_start,(0,-.102,1.651),(.056,0,0),(0,0,.039),(0,-1,0),'helmetID')
for s in (-1,1):
    box((s*.116,.016,1.6),(.044,.116,.058),'sand',.55)
    tube((s*.109,.008,1.498),(s*.14,.008,1.498),.066,.063,'ink',10)
    tube((s*.138,.008,1.498),(s*.15,.008,1.498),.056,.052,'ivory',10)
    box((s*.153,.008,1.499),(.012,.065,.056),'harness')
    box((s*.162,.008,1.500),(.008,.037,.029),'teal')
    box((s*.167,.008,1.501),(.004,.016,.018),'light')
section='Rescue pack'
bone='Chest'
box((0,.151,1.163),(.218,.126,.281),'leather',.5)
box((0,.176,1.176),(.211,.107,.264),'sand',.42)
box((0,.221,1.235),(.19,.042,.116),'teal',.4)
box((0,.248,1.204),(.171,.022,.147),'ivory',.48)
panel((0,.261,1.204),(-.076,0,0),(0,0,.063),'kitID')
for s in (-1,1):
    tube((s*.092,.143,1.294),(s*.085,.153,1.347),.014,.012,'ink')
    box((s*.089,.229,1.101),(.030,.019,.041),'brass')
tube((-.085,.153,1.347),(.085,.153,1.347),.012,.012,'harness')
for x in (-.080,-.028,.025,.079):
    tube((x,.239,1.004),(x,.239,1.089),.019,.02,'light',8)
    for z in (1.008,1.077):
        tube((x,.239,z),(x,.239,z+.015),.022,.022,'steel',8)
for s,side in ((-1,'R'),(1,'L')):
    section='Gloves and sleeves'
    bone='Arm.'+side
    b=rig.data.bones[bone]
    c=b.head_local.lerp(b.tail_local,.16)
    pad_start=len(parts[section][1])
    shell([(c.z-.066,.066,.068,c.x,c.y),(c.z-.043,.073,.082,c.x,c.y),(c.z+.038,.083,.086,c.x,c.y),(c.z+.069,.069,.077,c.x-s*.006,c.y),(c.z+.092,.048,.055,c.x-s*.013,c.y)],'ivory',10)
    # Patch is laid on the outward-sloping face of the armoured brassard.
    o=c+V((s*.079,0,.003))
    fitted_patch(pad_start,o,(0,s*.042,0),(0,0,.040),(s,0,0),'kitID')
    section='Trousers and rescue boots'
    bone='Shin.'+side
    c=rig.data.bones[bone].head_local
    box(c+V((0,-.094,-.045)),(.031,.009,.058),'teal')
section='Electrical stun device'
bone='WeaponDriver'
# A broad lightning badge and open luminous capacitor directly identify the handheld unit.
for s in (-1,1):
    box((s*.028,-.059,.056),(.013,.082,.069),'ink',.4)
    panel((s*.0355,-.059,.056),(0,s*.036,0),(0,0,.028),'charge')
box((0,-.172,.018),(.056,.078,.037),'lens',.45)
box((0,-.125,.104),(.044,.044,.012),'harness')
box((0,-.125,.114),(.026,.029,.01),'light')
# Grip targets retain Scout's wrist convention. Reserve the forward tip for VFX.
bpy.data.objects['MuzzlePoint'].location=(0,-.319,.058)
bpy.data.objects['BoreRear'].location=(0,.056,.058)
bpy.data.objects['SightUp'].location=(0,.056,.158)

for name,(vs,fs,uvs,groups) in parts.items():
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(vs,[],fs);mesh.update()
    mesh.uv_layers.new(name='Responder atlas').data.foreach_set('uv',[v for pair in uvs for v in pair])
    mesh.materials.append(material)
    if name=='Electrical stun device':
        gun.data=mesh
        continue
    obj=bpy.data.objects.new(name,mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.parent=rig
    for group in sorted(set(groups)):
        obj.vertex_groups.new(name=group).add([i for i,b in enumerate(groups) if b==group],1,'REPLACE')
    obj.modifiers.new('Responder skin','ARMATURE').object=rig
rig.animation_data.action=bpy.data.actions['Idle']
bpy.context.scene.frame_set(1)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.outliner.orphans_purge(do_recursive=True)
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'FieldMedic_Review.blend'),compress=True)
def export(path,objects,animated=False):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:o.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,axis_forward='Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',
        add_leaf_bones=False,use_triangles=True,bake_anim=animated,bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=animated,bake_anim_simplify_factor=.05,path_mode='STRIP')
gun.parent=None
gun.matrix_world=Matrix.Identity(4)
export(ART/'Weapons/FieldMedic_Stun.fbx',[gun,*gun.children])
export(ART/'Models/FieldMedic_Review.fbx',[rig,*rig.children],True)
print('MEDIC',len(parts),'sections,',len(bpy.data.actions),'actions,',sum(len(f)-2 for _,fs,_,_ in parts.values() for f in fs),'triangles')
