"""Apply the Heavy fit and walk to the existing review .blend. Other actions and the shotgun are retained."""
from math import cos, pi, radians, sin, sqrt
from pathlib import Path
import bpy
from mathutils import Matrix, Quaternion, Vector

TAU = 2*pi
STANCE = .54
TRAVEL = .80  # in-place sole travel during stance, in rig metres
V = Vector

def smooth(x):
    x = max(0, min(1, x))
    return x*x*(3-2*x)

def armor_fit(rig):
    for obj in rig.children:
        if obj.type != 'MESH' or obj.parent_type == 'BONE':
            continue
        part, _, side = obj.name.partition('_')
        sign = 1 if side == 'L' else -1
        ankle = rig.data.bones['Boot.'+(side or 'L')].head_local if side in ('L','R') else None
        if part == 'Boot':
            foot = obj.vertex_groups['Boot.'+side]
            shin = obj.vertex_groups.new(name='Shin.'+side)
        for v in obj.data.vertices:
            x,y,z = v.co
            if part in ('Vest','TorsoSuit','Cowl'):
                upper = smooth((z-.93)/.33)
                x *= 1.12+.13*upper
                # Keep the centre of the vest clear of both hands.
                y *= 1.12 if y>0 else 1.02+.10*smooth((abs(x)-.07)/.12)
            elif part in ('HipCloth','Belt'):
                x *= 1.09
                y *= 1.05
            elif part in ('Sleeve','Pauldron','Bracer','ForearmCloth'):
                upper = part in ('Sleeve','Pauldron')
                pivot = (.196 if upper else .275)*sign
                spread = .038 if upper else .011
                x = pivot+(x-pivot)*(1.17 if upper else 1.08)+sign*spread
                y *= 1.25 if part=='Pauldron' else 1.12
                if part=='Pauldron':
                    z = 1.28+(z-1.28)*1.06+.006
            elif part=='Backpack':
                # Expand toward the free side and rear, away from the diagonal back latch.
                x += .066*smooth((x+.18)/.41)
                y += .052*smooth((y-.11)/.15)*(.35+.65*smooth((x+.17)/.15))
                z = 1.18+(z-1.18)*1.075
            elif part in ('Trouser','ThighGear','LegArmor','ShinCloth','Sheath'):
                # The original inner edges crossed the centreline by up to 3 cm.
                # Recover inner-thigh clearance and put the extra padding on the outside.
                lateral = sign*x
                x = sign*(lateral+.038+.13*max(0,lateral-.055))
                y *= 1.09 if part in ('ThighGear','LegArmor') else 1.07
            elif part=='Boot':
                # Keep the outsole rigid. The tall boot shaft bends with the calf.
                cuff = smooth((z-.125)/.112)
                foot.add([v.index],1-cuff,'REPLACE')
                if cuff>0: shin.add([v.index],cuff,'REPLACE')
                x = ankle.x+(x-ankle.x)*(1-.075*smooth((-y-.023)/.105))+sign*(.009+.017*cuff)
                y = .01+(y-.01)*(1-.075*smooth((.15-z)/.15))
            v.co=(x,y,z)
        obj.data.update()

def walk(rig):
    scene = bpy.context.scene
    clip = bpy.data.actions['Walk']
    rig.animation_data.action = clip
    rest = {b.name:b.matrix_local.copy() for b in rig.data.bones}
    head = {b.name:b.head_local.copy() for b in rig.data.bones}
    def rotation(axis,angle):
        return Quaternion(V(axis),radians(angle))
    def place(bone,point,q):
        return Matrix.Translation(point)@q.to_matrix().to_4x4()@Matrix.Translation(-head[bone])

    # Retain the existing walk's upper-body motion relative to the spine.
    spine_keys=[]
    for frame in range(1,26):
        scene.frame_set(frame)
        spine_keys.append(rig.pose.bones['Spine'].matrix_basis.copy())
    shoe={}
    for side in ('R','L'):
        ankle=head['Boot.'+side]
        shoe[side]=[v.co.copy()-ankle for v in bpy.data.objects['Boot_'+side].data.vertices if v.co.z<.037]
    previous={}
    max_unreachable=0
    for index,spine in enumerate(spine_keys):
        phase=index/24
        scene.frame_set(index+1)
        wave=TAU*phase
        # The pelvis settles immediately after contact and moves over the supporting side.
        hip=V((-.022*sin(wave),-.008*cos(wave*2),.754-.020*cos(wave*2-.54)))
        yaw=-5*cos(wave)
        pelvis=rotation((0,0,1),yaw)@rotation((0,1,0),2.8*sin(wave))
        matrices={'Hips':place('Hips',hip,pelvis)}
        counter=rotation((0,0,1),-yaw*.70)@rotation((0,1,0),-1.7*sin(wave))
        matrices['Spine']=matrices['Hips']@place('Spine',head['Spine'],counter)@rest['Spine']@spine@rest['Spine'].inverted()
        for side,sign,t in [('R',-1,phase%1),('L',1,(phase+.5)%1)]:
            thigh,shin,boot=[n+'.'+side for n in ('Thigh','Shin','Boot')]
            forward = (t/STANCE-.5)*TRAVEL
            if t<=STANCE:
                pitch=-13*(1-smooth(t/.11))+28*smooth((t-.36)/(STANCE-.36))
                lift=0
            else:
                u=(t-STANCE)/(1-STANCE)
                # Hermite swing matches the velocity of the planted foot at both ends.
                forward=TRAVEL*(.5-smooth(u))+(TRAVEL/STANCE)*(1-STANCE)*u*(1-u)*(1-2*u)
                pitch=28-41*smooth((u-.06)/.81)
                lift=.084*sin(pi*u)**1.6
            q=rotation((1,0,0),pitch)
            sole=shoe[side]
            support=min(sole,key=lambda point:(q@point).z)
            # Roll around the supporting edge, then clear the toe on the return.
            target=head[boot]+V((sign*.029,forward+support.y-(q@support).y,0))
            target.z=-(q@support).z+lift+.001
            hip_socket=matrices['Hips']@head[thigh]
            axis=(target-hip_socket).normalized()
            upper=head[shin]-head[thigh]; lower=head[boot]-head[shin]
            distance=(target-hip_socket).length
            max_unreachable=max(max_unreachable,distance-upper.length-lower.length)
            d=min(distance,upper.length+lower.length-.0001)
            along=(d*d+upper.length_squared-lower.length_squared)/(2*d)
            pole=V((sign*.075,-1,0))
            knee=hip_socket+axis*along+(pole-axis*pole.dot(axis)).normalized()*sqrt(max(0,upper.length_squared-along*along))
            end=hip_socket+axis*d
            matrices[thigh]=place(thigh,hip_socket,upper.rotation_difference(knee-hip_socket))
            matrices[shin]=place(shin,knee,lower.rotation_difference(end-knee))
            matrices[boot]=place(boot,end,q)
        for name,world in matrices.items():
            bone=rig.pose.bones[name]
            parent=matrices.get(bone.parent.name,Matrix.Identity(4)) if bone.parent else Matrix.Identity(4)
            local=rest[name].inverted()@parent.inverted()@world@rest[name]
            loc,rot,_=local.decompose()
            if name in previous:rot.make_compatible(previous[name])
            previous[name]=rot.copy()
            bone.rotation_quaternion=rot
            bone.keyframe_insert('rotation_quaternion',frame=index+1,group=name)
            bone.location=loc
            bone.keyframe_insert('location',frame=index+1,group=name)
    print('Max unreachable ankle target in metres:',round(max_unreachable,5))
    if max_unreachable>.008: raise ValueError('Walk exceeds leg reach')
    rig.animation_data.action=bpy.data.actions['Idle']
    scene.frame_set(1)

def refine(rig):
    if rig.get('heavy_walk_fit')==1: return
    armor_fit(rig)
    walk(rig)
    rig['heavy_walk_fit']=1

if __name__=='__main__':
    source=Path(bpy.data.filepath)
    if source.name!='HeavySoldier_Review.blend':raise ValueError('Open the existing Heavy review source first')
    rig=bpy.data.objects['ReconRig']
    refine(rig)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(source),compress=True)
    gun=bpy.data.objects['HeavyTacticalShotgun']
    gun.parent=None
    bpy.ops.object.select_all(action='DESELECT')
    for obj in [rig,*rig.children]:obj.select_set(True)
    bpy.context.view_layer.objects.active=rig
    out=Path(__file__).resolve().parents[3]/'CargoSquad/Assets/_CargoSquad/Characters/Survivors/Heavy/Models/HeavySoldier_Review.fbx'
    bpy.ops.export_scene.fbx(filepath=str(out),use_selection=True,axis_forward='Z',axis_up='Y',
        apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,use_triangles=True,bake_anim=True,
        bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=True,
        bake_anim_simplify_factor=.05,path_mode='STRIP')
