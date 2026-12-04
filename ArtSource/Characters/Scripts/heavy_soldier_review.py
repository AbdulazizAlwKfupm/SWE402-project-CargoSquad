"""Fit the project's Heavy v4 art to the approved survivor animation rig (Blender 5.3)."""
from pathlib import Path
from math import radians
import random
import struct
import zlib
import bpy
from mathutils.bvhtree import BVHTree
from mathutils import Matrix, Vector

root = Path(__file__).resolve().parents[3]
sources = root / 'ArtSource/Characters/Survivors/Heavy/Blender'
art = root / 'CargoSquad/Assets/_CargoSquad/Characters/Survivors/Heavy'
palette = dict(ArmorOlive='86774e', PackShell='574e40', DarkSteel='484547', BareSteel='92908a',
               ClothCharcoal='39363a', ClothOlive='5e5845', WebbingTan='ac8a57', LeatherBrown='805d3c',
               BootLeather='51473b', Glove='615943', Rubber='29272a', HazardPaint='d67d23',
               OrangePaint='e48828', Brass='bb975b', ShellRed='9a4033', StockBrown='654b37',
               Skin='b48162', EyeWhite='d8cbb5', Iris='332b28', Brow='362c26', SafetyPlate='514942')
tiles = list(palette)
rng = random.Random(402)
pixels = []
for name, color in palette.items():
    base = bytes.fromhex(color)
    tile = [[base for x in range(32)] for y in range(32)]
    if name == 'HazardPaint':
        for y in range(32):
            for x in range(32):
                if (x-y//2)%16 < 7:
                    tile[y][x] = bytes.fromhex('493e35')
    if name == 'SafetyPlate':
        for y in range(3,29):
            for x in range(2,30):
                if 4 <= x <= 28 and 6 <= y <= 25 and (x-y//2)%11 < 6:
                    tile[y][x] = bytes.fromhex('ef922b')
                elif x in (2,29) or y in (3,28):
                    tile[y][x] = bytes.fromhex('9b825f')
        for x in (3,27):
            for y in (4,26):
                tile[y][x] = bytes.fromhex('c2b28a')
    for i in range(112):
        x,y = rng.randrange(32),rng.randrange(32)
        shade = rng.choice((.79,.87,.94,1.07,1.16))
        wear = bytes(min(255, round(c*shade)) for c in tile[y][x])
        for dx in range(rng.randint(1,4)):
            tile[y][(x+dx)%32] = wear
    pixels.append(tile)
pixels += [pixels[0]]*(32-len(pixels))
def chunk(key,data):
    return struct.pack('>I',len(data))+key+data+struct.pack('>I',zlib.crc32(key+data))
rows = b''.join(b'\0'+b''.join(pixels[y//32*8+x//32][y%32][x%32] for x in range(256)) for y in reversed(range(128)))
atlas = art/'Materials/Heavy_ReviewAtlas.png'
atlas.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',256,128,8,2,0,0,0))+chunk(b'IDAT',zlib.compress(rows))+chunk(b'IEND',b''))

bpy.ops.wm.open_mainfile(filepath=str(sources/'Heavy_v4.blend'))
kit = []
for obj in bpy.data.objects:
    if obj.type != 'MESH' or 'joint' not in obj:
        continue
    label = obj.name.removeprefix('HV4_')
    for modifier in list(obj.modifiers):
        if modifier.type != 'SOLIDIFY':
            obj.modifiers.remove(modifier)
    mod = obj.modifiers.new('Reduce bevels','DECIMATE')
    mod.ratio = .33 if len(obj.data.vertices)>800 else .78
    mesh = obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
    kit.append((label,obj['joint'],Vector(obj.parent['rest']),[obj.matrix_basis@v.co for v in mesh.vertices],
                [(tuple(f.vertices),mesh.materials[f.material_index].name.removeprefix('HV4_')) for f in mesh.polygons]))

bpy.ops.wm.open_mainfile(filepath=str(sources.parents[1]/'Scout/Blender/Scout_Recon.blend'))
scene = bpy.context.scene
rig = bpy.data.objects['ReconRig']
rig.data.name = 'Heavy industrial skeleton'
gun = bpy.data.objects['ScoutWeapon']
gun.name = 'HeavyTacticalShotgun'
for obj in list(rig.children):
    if obj.type == 'MESH' and obj != gun:
        bpy.data.objects.remove(obj,do_unlink=True)
material = bpy.data.materials.new('Heavy_ReviewAtlas')
material.use_nodes = True
tex = material.node_tree.nodes.new('ShaderNodeTexImage')
tex.image = bpy.data.images.load(str(atlas))
tex.image.pack()
tex.interpolation = 'Closest'
shader = material.node_tree.nodes.get('Principled BSDF')
material.node_tree.links.new(tex.outputs['Color'],shader.inputs['Base Color'])
shader.inputs['Roughness'].default_value = .84

bones = dict(PELVIS='Hips',CHEST='Chest',HEAD='Head',UARM='Arm',FARM='Forearm',HAND='Hand',
             THIGH='Thigh',SHIN='Shin',FOOT='Boot',GUN='WeaponDriver')
def map_height(z):
    heights = [(-.003,0),(.10,.118),(.50,.493),(.94,.86),(1.16,1.034),(1.49,1.294),(1.58,1.37),(1.945,1.702)]
    for (a,b),(c,d) in zip(heights,heights[1:]):
        if z <= c: break
    return b+(z-a)*(d-b)/(c-a)

def fit(label,key,side,b,origin,p):
    d = p-origin
    if key=='GUN':
        # Compress the look-dev stock and fore-end for the recon right-hand transfer envelope.
        return Vector((d.x*.98,d.y*(.63 if d.y<0 else .50),d.z*.84+.008))
    if key in ('UARM','FARM','HAND'):
        span = {'UARM':.30,'FARM':.265,'HAND':.211}[key]
        factor = .61 if key=='HAND' else .70
        q = b.head_local.lerp(b.tail_local,-d.z/span)+Vector((d.x*factor,d.y*factor,0))
        if key=='HAND' and side=='L':
            q = b.head_local+Matrix.Rotation(radians(-91),3,'X')@(q-b.head_local)
        if key=='UARM':
            q.x += (.017 if side=='L' else -.017)
        return q
    if key in ('THIGH','SHIN','FOOT'):
        f = .69 if key != 'FOOT' else .76
        z = map_height(p.z)
        t = (z-b.head_local.z)/(b.tail_local.z-b.head_local.z) if key!='FOOT' else 0
        mid = b.head_local.lerp(b.tail_local,t)
        return Vector((mid.x+d.x*f,mid.y+p.y*(.71 if key!='FOOT' else .67),z))
    if key=='HEAD':
        return Vector((p.x*.90,p.y*.87,map_height(p.z)))
    if label=='Backpack':
        # Leave a channel beside the frame for the diagonal shotgun latch.
        return Vector((p.x*.55+.024,p.y*(.56 if p.y<0 else .41)+.011,1.15+(p.z-1.39)*.65))
    return Vector((p.x*(.73 if key=='CHEST' else .70),p.y*(.56 if p.y<0 else .65),map_height(p.z)))

body = []
for label,joint,origin,vertices,faces in kit:
    key,_,side=joint.partition('_')
    name=bones[key]+('.'+side if side else '')
    points=[fit(label,key,side,rig.data.bones[name],origin,p) for p in vertices]
    mesh=bpy.data.meshes.new(label)
    mesh.from_pydata(points,[],[f for f,c in faces])
    mesh.update()
    uv=[]
    for face,color in faces:
        tile=tiles.index(color)
        pts=[points[i] for i in face]
        normal=(pts[1]-pts[0]).cross(pts[2]-pts[0])
        a,b=[(1,2),(0,2),(0,1)][max(range(3),key=lambda i:abs(normal[i]))]
        lo=min(p[a] for p in pts); bot=min(p[b] for p in pts)
        extent=max(max(p[a]-lo,p[b]-bot) for p in pts)
        scale=min(180,29/max(extent,.0001))
        xoff,yoff=(rng.uniform(1,max(1,30-extent*scale)) for i in range(2))
        if color=='HazardPaint':
            # Use a continuous diagonal pattern across adjacent coplanar triangles.
            for p in pts:
                uv.extend(((tile%8*32+1+30*(.5+p[a]*1.36)%30)/256,
                           (tile//8*32+1+30*(.5+p[b]*1.36)%30)/128))
        else:
            for p in pts:
                uv.extend(((tile%8*32+xoff+(p[a]-lo)*scale)/256,(tile//8*32+yoff+(p[b]-bot)*scale)/128))
    if label=='Backpack' or label.startswith('LegArmor'):
        # The warning panels follow the actual shell, including the facets on each shin.
        rear=label=='Backpack'
        zcenter=1.20 if rear else .255
        xcenter=.024 if rear else (.099 if side=='L' else -.099)
        width,height=(.164,.078) if rear else (.081,.036)
        sign=1 if rear else -1
        surface=BVHTree.FromPolygons(points,[f for f,_ in faces])
        panel=[]; quads=[]; texcoords=[]
        for row in range(5):
            for col in range(13):
                u=col/12;v=row/4
                x=xcenter+width*(u-.5); z=zcenter+height*(v-.5)
                point,_,_,_=surface.ray_cast(Vector((x,sign,z)),Vector((0,-sign,0)))
                if point is None:
                    raise ValueError('Safety panel exceeds '+label)
                panel.append(point+Vector((0,sign*.003,0)))
                texcoords.append((u,v))
        for row in range(4):
            for col in range(12):
                k=row*13+col
                q=(k,k+13,k+14,k+1) if rear else (k,k+1,k+14,k+13)
                quads.append(q)
        base=len(points)
        mesh.clear_geometry()
        mesh.from_pydata(points+panel,[],[f for f,_ in faces]+[tuple(base+k for k in q) for q in quads])
        mesh.update()
        tile=tiles.index('SafetyPlate')
        for q in quads:
            for k in q:
                u,v=texcoords[k]
                uv.extend(((tile%8*32+.5+31*u)/256,(tile//8*32+.5+31*v)/128))
        points+=panel
    mesh.uv_layers.new(name='Industrial kit').data.foreach_set('uv',uv)
    mesh.materials.append(material)
    if key=='GUN':
        gun.data=mesh
    else:
        obj=bpy.data.objects.new(label,mesh)
        scene.collection.objects.link(obj)
        obj.parent=rig
        obj.vertex_groups.new(name=name).add(list(range(len(points))),1,'REPLACE')
        obj.modifiers.new('Heavy skin','ARMATURE').object=rig
        body.append(obj)

muzzle=bpy.data.objects['MuzzlePoint']
muzzle.location=(0,-.470,.080)
bpy.data.objects['LeftHandGrip'].location=(.007,-.163,.023)

# Author a complete repeatable shell insert and a braced right-shoulder charge.
# The gestures keep the exact neutral endpoints and compatible recon action bindings.
def gesture(name,stages):
    rig.animation_data.action=bpy.data.actions['Idle']
    scene.frame_set(1)
    rests={b.name:b.matrix_basis.copy() for b in rig.pose.bones}
    action=bpy.data.actions.new(name)
    action.use_fake_user=True
    rig.animation_data.action=action
    for frame,lean,twist,lift,roll in stages:
        for bone in rig.pose.bones:
            bone.matrix_basis=rests[bone.name]
            turns={'Chest':(lean,twist,0),'Head':(-lean*.35,-twist*.4,0),
                   'WeaponDriver':(lift,0,roll),'Arm.L':(lift*.5,roll*.25,0),'Forearm.L':(lift*.3,0,0)}
            if bone.name in turns:
                mat=bone.matrix_basis.copy()
                for angle,axis in zip(turns[bone.name],'XYZ'):
                    mat=mat@Matrix.Rotation(radians(angle),4,axis)
                bone.matrix_basis=mat
            bone.keyframe_insert(data_path='location',frame=frame)
            prop={'QUATERNION':'rotation_quaternion','AXIS_ANGLE':'rotation_axis_angle'}.get(bone.rotation_mode,'rotation_euler')
            bone.keyframe_insert(data_path=prop,frame=frame)
gesture('Reload',[(1,0,0,0,0),(5,4,-7,-12,16),(10,6,-9,-18,24),(14,2,-4,-9,11),(17,0,0,0,0)])
gesture('Bash',[(1,0,0,0,0),(4,8,-12,-7,-8),(8,-17,23,13,20),(12,-13,18,9,13),(17,0,0,0,0)])
rig.animation_data.action=bpy.data.actions['Idle']
scene.frame_set(1)
bpy.ops.outliner.orphans_purge(do_recursive=True)
bpy.context.preferences.filepaths.save_version=0
# Apply the same fit when rebuilding from the original mannequin.
import runpy
runpy.run_path(str(Path(__file__).with_name('refine_heavy_walk.py')))['refine'](rig)
runpy.run_path(str(Path(__file__).with_name('refine_heavy_equipment.py')))['refine'](rig)
bpy.ops.wm.save_as_mainfile(filepath=str(sources/'HeavySoldier_Review.blend'),compress=True)
def export(filename,objects,animate=False):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects: obj.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.export_scene.fbx(filepath=str(art/('Models' if animate else 'Weapons')/filename),use_selection=True,axis_forward='Z',axis_up='Y',
        apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,use_triangles=True,bake_anim=animate,
        bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=animate,
        bake_anim_simplify_factor=.05,path_mode='STRIP')
gun.parent=None
gun.matrix_world=Matrix.Identity(4)
export('HeavyTacticalShotgun.fbx',[gun,*gun.children])
export('HeavySoldier_Review.fbx',[rig,*rig.children],True)
print('Heavy:',len(body),'body parts,',len(bpy.data.actions),'actions. Standing height',1.14*max(v.co.z for o in body for v in o.data.vertices))
