"""Refine the approved Scout .blend in place. Open the source before running this pass.
Example: blender -b ArtSource/Characters/Survivors/Scout/Blender/Scout_Recon.blend -P ArtSource/Characters/Scripts/refine_scout_recon.py
"""
from pathlib import Path
from math import pi, cos, sin, sqrt, radians
import bpy
import bmesh
from mathutils import Matrix, Quaternion, Vector

V = Vector
rig = bpy.data.objects["ReconRig"]
gun = bpy.data.objects["ScoutWeapon"]
legs = bpy.data.objects["Field trousers and boots"]
scene = bpy.context.scene
source = Path(bpy.data.filepath)
art = Path(__file__).resolve().parents[3] / "CargoSquad/Assets/_CargoSquad/Characters/Survivors/Scout"
rest = {b.name: b.matrix_local.copy() for b in rig.data.bones}
heads = {b.name: b.head_local.copy() for b in rig.data.bones}
tips = {b.name: b.tail_local.copy() for b in rig.data.bones}
grab = {s: bpy.data.objects[n].location.copy() for s,n in [('R','RightHandGrip'),('L','LeftHandGrip')]}
driver = "WeaponDriver"
origin = heads[driver]

def smooth(t):
    t = max(0, min(1, t))
    return t*t*(3-2*t)

def turn(axis, angle):
    return Quaternion(V(axis), radians(angle))

def orient(yaw, pitch):
    return turn((0,0,1),yaw) @ turn((1,0,0),pitch)

def place(name, head, rot):
    return Matrix.Translation(head) @ rot.to_matrix().to_4x4() @ Matrix.Translation(-heads[name])

def solve(m, a, b, c, parent, target, pole, tip_rotation):
    start = m[parent] @ heads[a]
    axis = (target-start).normalized()
    ab, bc = tips[a]-heads[a], tips[b]-heads[b]
    d = max(abs(ab.length-bc.length)+.0001, min(ab.length+bc.length-.0001,(target-start).length))
    along = (d*d+ab.length_squared-bc.length_squared)/(2*d)
    joint = start + axis*along + (pole-axis*pole.dot(axis)).normalized()*sqrt(max(0,ab.length_squared-along*along))
    end = start+axis*d
    m[a] = place(a,start,ab.rotation_difference(joint-start))
    m[b] = place(b,joint,bc.rotation_difference(end-joint))
    m[c] = place(c,end,tip_rotation)

def add_rings(mesh, rings, tile, group=None):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    deform = bm.verts.layers.deform.verify() if group is not None else None
    uv = bm.loops.layers.uv.active
    rows = []
    for ring in rings:
        row = [bm.verts.new(co) for co in ring]
        if deform:
            for v in row:
                v[deform][group] = 1
        rows.append(row)
    faces = [bm.faces.new(rows[0][::-1]), bm.faces.new(rows[-1])]
    for lo,hi in zip(rows,rows[1:]):
        for i in range(len(lo)):
            j=(i+1)%len(lo)
            faces.append(bm.faces.new([lo[i],lo[j],hi[j],hi[i]]))
    for face in faces:
        for i,loop in enumerate(face.loops):
            a=2*pi*i/len(face.loops)
            loop[uv].uv=((32*(tile%4)+16+10*cos(a))/128,(32*(tile//4)+16+10*sin(a))/128)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

def refine_meshes():
    # Reshape the existing weighted toe box and outsole, keeping the ankle pivot and old UV islands.
    for s,sign in [('R',-1),('L',1)]:
        idx=legs.vertex_groups['Boot.'+s].index
        x=sign*.102
        for v in legs.data.vertices:
            if any(g.group==idx for g in v.groups):
                toe=smooth((.02-v.co.y)/.16)
                v.co.x=x+(v.co.x-x)*(.86+.12*toe)
                v.co.y=.01+(v.co.y-.01)*(1+.10*toe)
                if .035<v.co.z<.09:
                    v.co.z-=.005*toe
        def welt(z,w,depth,cy):
            outline=[(-.70,-1),(.70,-1),(1,-.72),(.93,.30),(.80,.94),(-.80,.94),(-.93,.30),(-1,-.72)]
            return [(x+dx*w,cy+dy*depth,z) for dx,dy in outline]
        add_rings(legs.data,[welt(.005,.060,.128,-.046),welt(.020,.062,.128,-.046),welt(.026,.060,.126,-.046)],8,idx)
        for cy,w in [(-.145,.048),(-.113,.060),(-.081,.061),(.039,.047)]:
            add_rings(legs.data,[welt(.001,w,.009,cy),welt(.013,w+.002,.011,cy)],0,idx)
    # Closed low-poly cosmetic cylinder on the existing weapon mesh. All surfaces sample the existing atlas.
    def ring(y,r):
        return [(r*cos(i*pi/6),y,.059+r*sin(i*pi/6)) for i in range(12)]
    add_rings(gun.data,[ring(-.349,.023),ring(-.360,.030),ring(-.468,.030),ring(-.478,.027)],8)
    add_rings(gun.data,[ring(-.365,.031),ring(-.372,.031)],10)
    add_rings(gun.data,[ring(-.466,.031),ring(-.471,.031)],10)
    add_rings(gun.data,[ring(-.478,.014),ring(-.479,.014)],0)
    bpy.data.objects["MuzzlePoint"].location.y=-.480

# The dominant hand follows the grip through every waypoint. The support hand releases
# before the right arm passes the flank and meets the fore-end on the reverse trip.
path = [
    (0,(-.090,-.183,1.061),42,20),
    (.20,(-.100,-.145,1.022),39,28),
    (.44,(-.244,-.107,1.080),-23,10),
    (.70,(-.273,.069,1.155),-55,-50),
    (.91,(-.169,.219,1.116),-8,-76),
    (1,(-.151,.224,1.085),0,-77)]
def weapon_path(t):
    for (a,p,ya,pa),(b,q,yb,pb) in zip(path,path[1:]):
        if t<=b:
            u=smooth((t-a)/(b-a))
            return V(p).lerp(V(q),u),orient(ya,pa).slerp(orient(yb,pb),u)
    return V(path[-1][1]),orient(*path[-1][2:])

def refine_actions():
    actions=bpy.data.actions
    for name in ['Holster','Unholster']:
        clip=actions['Idle'].copy()
        clip.name=name
        clip.use_fake_user=True
        # Copying Idle provides the complete stable standing base and original action slot.
        slot=clip.slots[0]
        for layer in clip.layers:
            for strip in layer.strips:
                bag=strip.channelbag(slot)
                for curve in bag.fcurves:
                    for key in curve.keyframe_points:
                        key.co.x=1+(key.co.x-1)*.5
                    curve.update()
    for name in ['Idle','Walk','Run','Aim','Shoot','Hit','Pickup','Drop','CarryIdle','CarryWalk','Holster','Unholster']:
        clip=actions[name]
        rig.animation_data.action=clip
        length=round(clip.frame_range.y)-1
        samples=[]
        for f in range(1,length+2):
            scene.frame_set(f)
            samples.append({b.name:b.matrix.copy()@rest[b.name].inverted() for b in rig.pose.bones})
        prev={}
        for i,baseline in enumerate(samples):
            t=i/length
            scene.frame_set(i+1)
            m=baseline.copy()
            changed=[]
            gait=name in ['Walk','Run','CarryWalk']
            static=name in ['Idle','Aim','Shoot','CarryIdle','Holster','Unholster']
            if static or name in ['Run','Walk']:
                hip=baseline['Hips']@heads['Hips']
                if static:
                    m['Hips']=samples[0]['Hips']
                else:
                    # Lower the pelvis at contact to allow a longer, planted stance.
                    hip.z=(.730 if name=='Run' else .741)+(.022 if name=='Run' else .010)*cos(4*pi*(t-.38))
                    m['Hips']=place('Hips',hip,baseline['Hips'].to_quaternion())
                delta=m['Hips']@baseline['Hips'].inverted()
                for n in rest:
                    if n!='Hips':
                        m[n]=delta@baseline[n]
                changed.append('Hips')
            if name in ['Idle','Holster','Unholster']:
                breath=.75*sin(2*pi*t) if name=='Idle' else 0
                parent=m['Spine']
                before=m['Chest']
                m['Chest']=parent@place('Chest',heads['Chest'],turn((1,0,0),2+breath))
                for n in ['Head',driver,'Arm.R','Forearm.R','Hand.R','Arm.L','Forearm.L','Hand.L']:
                    m[n]=m['Chest']@before.inverted()@m[n]
                changed.append('Chest')
            for s,sign in [('R',-1),('L',1)]:
                a,b,c=[p+'.'+s for p in ('Thigh','Shin','Boot')]
                if name=='CarryWalk':
                    continue
                frac=(t+(.5 if s=='L' else 0))%1
                travel=lift=pitch=0
                if gait:
                    span,stance=(.755,.222) if name=='Run' else (.628,.32)
                    if frac<stance:
                        travel=span*(frac/stance-.5)
                    else:
                        swing=(frac-stance)/(1-stance)
                        travel=span*(.5-smooth(swing))
                        lift=(.211 if name=='Run' else .102)*sin(pi*swing)**1.25
                        pitch=(-25 if name=='Run' else -12)*sin(pi*swing)**2
                target=heads[c]+V((sign*.006,travel,lift))
                solve(m,a,b,c,'Hips',target,V((0,-1,0)),turn((1,0,0),pitch))
                changed.extend([a,b,c])
            cargo=name in ['Pickup','Drop','CarryIdle','CarryWalk']
            transfer=name in ['Holster','Unholster']
            if cargo or transfer:
                p=t if name=='Holster' else 1-t if name=='Unholster' else 1
                pos,q=weapon_path(p)
                m[driver]=m['Chest']@place(driver,pos,q)
                changed.append(driver)
                for s,sign in [('R',-1),('L',1)]:
                    a,b,c=[n+'.'+s for n in ('Arm','Forearm','Hand')]
                    contact=m[driver]@(origin+grab[s])
                    free=m['Chest']@V((sign*.177,-.126,1.031))
                    stowed=contact if s=='R' else free
                    if transfer:
                        target=contact if s=='R' else contact.lerp(free,smooth((p-.17)/.30))
                    else:
                        progress=t if name=='Pickup' else 1-t if name=='Drop' else 1
                        hand_target=V((sign*.17,-.218,1.018-.21*sin(pi*progress)**2))
                        target=stowed.lerp(hand_target,smooth(progress/.65))
                    solve(m,a,b,c,'Chest',target,V((sign*.78,.5,-.66)),m['Chest'].to_quaternion()@turn((1,0,0),8 if s=='R' else -28))
                    changed.extend([a,b,c])
            for n in changed:
                bone=rig.pose.bones[n]
                parent=bone.parent
                local=rest[n].inverted()@(m[parent.name].inverted() if parent else Matrix.Identity(4))@m[n]@rest[n]
                loc,rot,_=local.decompose()
                if n in prev: rot.make_compatible(prev[n])
                prev[n]=rot.copy()
                bone.rotation_quaternion=rot
                bone.keyframe_insert('rotation_quaternion',frame=i+1,group=n)
                if n in ['Hips',driver]:
                    bone.location=loc
                    bone.keyframe_insert('location',frame=i+1,group=n)

def export(path, objects, animate=False):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects: obj.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,axis_forward='Z',axis_up='Y',
        apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,use_triangles=True,
        bake_anim=animate,bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=animate,bake_anim_simplify_factor=.05,path_mode='STRIP')

export_weapon = not rig.get("scout_refinements") or not (art/"Weapons/Scout_Recon_SMG.fbx").exists()
if not rig.get("scout_refinements"):
    refine_meshes()
    refine_actions()
    rig.animation_data.action=bpy.data.actions['Holster']
    scene.frame_set(25)
    socket=bpy.data.objects.new("BackWeaponSocket",None)
    scene.collection.objects.link(socket)
    socket.empty_display_size=.035
    socket.parent=rig
    socket.parent_type='BONE'
    socket.parent_bone='Chest'
    bpy.context.view_layer.update()
    socket.matrix_world=bpy.data.objects['MountOrigin'].matrix_world.copy()
    rig['scout_refinements']=1
if not rig.get('scout_final_motion'):
    import runpy
    runpy.run_path(str(Path(__file__).with_name('scout_final_motion.py')))['finish'](globals())
    rig['scout_final_motion']=1
rig.animation_data.action=bpy.data.actions['Idle']
scene.frame_set(1)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(source),compress=True)
# Detach only in the export session. The saved source retains the animated attachment.
gun.parent=None
gun.matrix_world=Matrix.Identity(4)
if export_weapon:
    export(art/'Weapons/Scout_Recon_SMG.fbx',[gun]+list(gun.children))
export(art/'Models/Scout_Recon.fbx',[rig]+[o for o in rig.children if o!=gun],True)

