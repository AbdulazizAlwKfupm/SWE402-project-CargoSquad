"""Final in-place art pass, called by refine_scout_recon.py with its rig and mesh helpers."""
from math import pi, sin, cos
from mathutils import Vector, Quaternion
import bpy
import bmesh

V = Vector
TAU = 2*pi


def replace_boots(legs, add):
    mesh = legs.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    weights = bm.verts.layers.deform.active
    ids = {legs.vertex_groups["Boot."+s].index for s in ("R","L")}
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if ids.intersection(v[weights].keys())], context='VERTS')
    bm.to_mesh(mesh)
    bm.free()
    # Slender shaft follows the shin. The shaped shoe and its detailing follow the foot.
    for side,sign in (("R",-1),("L",1)):
        x = sign*.102
        group = legs.vertex_groups["Boot."+side].index
        shin = legs.vertex_groups["Shin."+side].index
        for v in mesh.vertices:
            if v.co.z < .245 and any(w.group==shin for w in v.groups):
                blend = min(1,(.245-v.co.z)/.065)
                v.co.x = x+(v.co.x-x)*(1-.23*blend)
                v.co.y = .01+(v.co.y-.01)*(1-.14*blend)
        # Anatomical sole outline, slightly asymmetrical around the ball and the arch.
        plan=[(-.024,-.141),(-.004,-.151),(.018,-.147),(.034,-.132),(.044,-.104),
              (.047,-.074),(.038,-.031),(.032,.002),(.036,.038),(.028,.057),
              (.013,.064),(-.014,.064),(-.030,.056),(-.035,.039),(-.031,0),
              (-.036,-.041),(-.046,-.079),(-.044,-.105),(-.037,-.127)]
        def rim(z,scale):
            return [(x+sign*a*scale, y, z + .007*max(0,(-y-.136)/.016)) for a,y in plan]
        def rings(rows,tile):
            # Mirroring the left shoe also reverses its winding.
            add(mesh,[r if sign>0 else list(reversed(r)) for r in rows],tile,group)
        rings([rim(.000, .95),rim(.009,1),rim(.014,.98)],8)
        rings([rim(.014,.975),rim(.018,.96)],0)
        def cross(y,w,roof,base):
            return [(x+sign*u*w,y,base+(roof-base)*h) for u,h in
                    [(-.84,0),(.84,0),(1,.27),(.91,.65),(.52,.94),(0,1),(-.55,.94),(-.92,.65),(-1,.27)]]
        sections=[(.061,.025,.078),(.051,.034,.112),(.029,.036,.150),
                  (.005,.037,.156),(-.022,.038,.13),(-.052,.039,.093),
                  (-.078,.045,.073),(-.098,.044,.061),(-.119,.038,.053),
                  (-.137,.026,.045),(-.146,.012,.036)]
        rings([cross(y,w,h,.017) for y,w,h in sections],0)
        # Thin olive tongue, tapered dark toe rand and heel reinforcement.
        rings([cross(y,w,h,h-.008) for y,w,h in
               [(-.020,.026,.137),(-.045,.026,.109),(-.069,.023,.085),(-.087,.022,.071)]],5)
        rings([cross(y,w,h,.018) for y,w,h in [(-.108,.042,.061),(-.130,.032,.050),(-.145,.015,.038)]],6)
        rings([cross(y,w,h,.019) for y,w,h in [(.063,.025,.070),(.056,.033,.084),(.045,.035,.091)]],5)
        def cord(a,b,r,tile):
            a,b=V(a),V(b)
            axis=(b-a).normalized()
            u=axis.cross(V((0,0,1))).normalized()
            v=axis.cross(u)
            add(mesh,[[p+r*(u*cos(i*TAU/5)+v*sin(i*TAU/5)) for i in range(5)] for p in (a,b)],tile,group)
        for j,(y,z) in enumerate([(-.075,.083),(-.061,.094),(-.047,.109),(-.033,.124)]):
            cord((x-.024,y-.005,z-.008),(x+.024,y+.005,z+.002),.0028,7)
            cord((x+.024,y-.005,z-.008),(x-.024,y+.005,z+.002),.0024,6)
        for j in range(4):
            y=-.101+j*.013
            cord((x+sign*.041,y,.041+j*.004),(x+sign*.040,y+.006,.044+j*.004),.0018,7)


def spline(keys,t):
    """Cubic Hermite interpolation with shared time derivatives at the interior poses."""
    for i in range(len(keys)-1):
        a,p=keys[i]; b,q=keys[i+1]
        if t<=b+1e-8:
            prev=keys[max(0,i-1)]; nxt=keys[min(len(keys)-1,i+2)]
            u=max(0,min(1,(t-a)/(b-a)))
            return tuple((2*u**3-3*u*u+1)*p[k]+(-2*u**3+3*u*u)*q[k]
                         +(u**3-2*u*u+u)*(b-a)*((q[k]-prev[1][k])/(b-prev[0]) if i else 0)
                         +(u**3-u*u)*(b-a)*((nxt[1][k]-p[k])/(nxt[0]-a) if i+2<len(keys) else 0)
                         for k in range(len(p)))
    return keys[-1][1]


def finish(g):
    rig=g['rig']; scene=g['scene']; rest=g['rest']; heads=g['heads']; origin=g['origin']
    turn=g['turn']; place=g['place']; smooth=g['smooth']; solve=g['solve']; grab=g['grab']
    replace_boots(g['legs'],g['add_rings'])
    arcs=[(0,(-.090,-.183,1.061,42,20,0)),(.20,(-.109,-.178,1.024,32,33,-5)),
          (.40,(-.196,-.150,1.026,0,21,-13)),(.61,(-.248,-.018,1.087,-28,-20,-16)),
          (.81,(-.233,.144,1.119,-24,-65,-11)),(1,(-.185,.227,1.085,0,-77,-6))]
    def gun_pose(t):
        x,y,z,yaw,pitch,bank=spline(arcs,t)
        return V((x,y,z)),turn((0,1,0),bank)@g['orient'](yaw,pitch)
    def read(name):
        rig.animation_data.action=bpy.data.actions[name]
        scene.frame_set(1)
        return {b.name:b.matrix.copy()@rest[b.name].inverted() for b in rig.pose.bones}
    idle=read("Idle")
    start_gun_rot=gun_pose(0)[1]
    wrist_offsets={s:start_gun_rot.inverted()@idle['Chest'].to_quaternion().inverted()@
                   idle['Hand.'+s].to_quaternion() for s in ('R','L')}
    def arm(m,s,target,pole,wrist,shift):
        a,b,c=[n+'.'+s for n in ('Arm','Forearm','Hand')]
        chest=m['Chest']
        m['Chest']=chest @ g['Matrix'].Translation(shift)
        solve(m,a,b,c,'Chest',target,pole,wrist)
        m['Chest']=chest
    for name,length in [('Holster',36),('Unholster',30),('Pickup',22),('Drop',20),('CarryIdle',40),('CarryWalk',26)]:
        action=bpy.data.actions[name]
        rig.animation_data.action=action
        old_length=round(action.frame_range.y)-1
        samples=[]
        for f in range(length+1):
            at=1+old_length*f/length
            scene.frame_set(int(at),subframe=at-int(at))
            samples.append({b.name:b.matrix.copy()@rest[b.name].inverted() for b in rig.pose.bones})
        last={}
        for f in range(length+1):
            t=f/length
            m=samples[f].copy(); changed=[]
            transfer=name in ('Holster','Unholster')
            if transfer:
                amount=t if name=='Holster' else 1-t
                p=smooth(min(1,amount/.92))
                pos,q=gun_pose(p)
                reach=sin(pi*p)**1.35
                for n,parent,yaw,roll in [('Spine','Hips',-8,1.8),('Chest','Spine',-12,2.4),('Head','Chest',13,-3)]:
                    base=idle[parent].inverted()@idle[n]
                    m[n]=m[parent]@place(n,heads[n],turn((0,0,1),yaw*reach)@turn((0,1,0),roll*reach))@base
                    changed.append(n)
            else:
                pos,q=gun_pose(1)
            m['WeaponDriver']=m['Chest']@place('WeaponDriver',pos,q)
            changed.append('WeaponDriver')
            for s,sign in [('R',-1),('L',1)]:
                a,b,c=[n+'.'+s for n in ('Arm','Forearm','Hand')]
                grip=m['WeaponDriver']@(origin+grab[s])
                rotation=m['Chest'].to_quaternion()@q@wrist_offsets[s]
                shift=V((0,0,0))
                pole=V((sign*.44,.69,-.87))
                if transfer:
                    reach=sin(pi*p)
                    shift=V((sign*.006*reach,(.035 if sign<0 else -.007)*reach,.012*reach))
                    if sign<0:
                        pole=V((-.46+.14*p,.59+.29*p,-.92+.3*p))
                    else:
                        release=smooth((p-.13)/.31)
                        free=m['Chest']@V((.177,-.126,1.031))
                        grip=grip.lerp(free,release)
                        rotation=rotation.slerp(m['Chest'].to_quaternion()@turn((1,0,0),-28),release)
                else:
                    if s!='R' or name not in ('Pickup','Drop'): continue
                    stow=1-smooth((t if name=='Pickup' else 1-t)/.35)
                    if stow==0: continue
                    grip=(m[c]@heads[c]).lerp(grip,stow)
                    rotation=m[c].to_quaternion().slerp(rotation,stow)
                arm(m,s,grip,pole,rotation,shift)
                changed.extend([a,b,c])
            for n in changed:
                b=rig.pose.bones[n]
                local=rest[n].inverted()@m[b.parent.name].inverted()@m[n]@rest[n] if b.parent else rest[n].inverted()@m[n]@rest[n]
                loc,rot,_=local.decompose()
                if n in last: rot.make_compatible(last[n])
                last[n]=rot.copy()
                b.rotation_quaternion=rot
                b.keyframe_insert('rotation_quaternion',frame=f+1,group=n)
                if n in ('Hips','WeaponDriver','Arm.L','Arm.R'):
                    b.location=loc
                    b.keyframe_insert('location',frame=f+1,group=n)
    rig.animation_data.action=bpy.data.actions['Holster']
    scene.frame_set(37)
    bpy.data.objects['BackWeaponSocket'].matrix_world=bpy.data.objects['MountOrigin'].matrix_world.copy()

