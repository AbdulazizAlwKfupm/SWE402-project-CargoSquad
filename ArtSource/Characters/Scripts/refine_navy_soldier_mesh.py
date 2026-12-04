"""Apply the Navy mesh fitting pass to the saved Navy review source in place.
blender -b ArtSource/Characters/Survivors/NavySoldier/Blender/NavySoldier_Review.blend -P ArtSource/Characters/Scripts/refine_navy_soldier_mesh.py
"""
from pathlib import Path
from math import cos, sin, pi
import bpy
import bmesh
from mathutils import Vector

V=Vector
COLORS='black fabric navy plate edge strap khaki ochre orange skin ivory glass gleam rubber brass badge'.split()


class Surface:
    def __init__(self):
        self.vertices=[]
        self.weights=[]
        self.faces=[]
        self.colors=[]

    def vertex(self,p,weights):
        self.vertices.append(tuple(p))
        self.weights.append(weights.copy())
        return len(self.vertices)-1

    def face(self,f,color):
        self.faces.append(tuple(f))
        self.colors.append(color)

    def bridge(self,first,second,color,reverse=False):
        for i in range(len(first)):
            j=(i+1)%len(first)
            f=(first[i],first[j],second[j],second[i])
            self.face(f[::-1] if reverse else f,color)

    def finish(self,obj):
        old=obj.data
        mesh=bpy.data.meshes.new(old.name+' fitted')
        mesh.from_pydata(self.vertices,[],self.faces)
        mesh.materials.append(old.materials[0])
        mesh.update()
        uv=mesh.uv_layers.new(name='Dock atlas')
        for polygon,color in zip(mesh.polygons,self.colors):
            tile=COLORS.index(color)
            u,v=((1,2),(0,2),(0,1))[max(range(3),key=lambda a:abs(polygon.normal[a]))]
            pts=[mesh.vertices[i].co for i in polygon.vertices]
            x=min(p[u] for p in pts); y=min(p[v] for p in pts)
            size=max(.001,max(max(p[u]-x,p[v]-y) for p in pts))
            scale=min(155,27/size)
            for li,p in zip(polygon.loop_indices,pts):
                uv.data[li].uv=((32*(tile%4)+2+scale*(p[u]-x))/128,
                                (32*(tile//4)+2+scale*(p[v]-y))/128)
        obj.data=mesh
        for i,weights in enumerate(self.weights):
            for bone,weight in weights.items():
                group=obj.vertex_groups.get(bone) or obj.vertex_groups.new(name=bone)
                group.add([i],weight,'REPLACE')
        if not old.users: bpy.data.meshes.remove(old)


def islands(bm):
    pending=set(bm.verts)
    while pending:
        group=[pending.pop()]
        for v in group:
            for e in v.link_edges:
                n=e.other_vert(v)
                if n in pending:
                    pending.remove(n)
                    group.append(n)
        yield group


def edit_parts(obj,edit):
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    layer=bm.loops.layers.uv.active
    for verts in list(islands(bm)):
        center=sum((v.co for v in verts),V((0,0,0)))/len(verts)
        uv=next(iter(verts[0].link_loops))[layer].uv
        color=COLORS[min(3,int(uv.x*4))+4*min(3,int(uv.y*4))]
        edit(bm,verts,center,color)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def headset(obj):
    def remove_tape(bm,verts,c,color):
        if color=='orange' and c.z>1.64:
            bmesh.ops.delete(bm,geom=verts,context='VERTS')
    edit_parts(obj,remove_tape)
    # A single spring band with a rubber edge and a continuous orange outer face.
    arc=[(0,1.761),(.055,1.755),(.104,1.729),(.143,1.687),
         (.157,1.643),(.16,1.596),(.158,1.548)]
    path=[(-x,z) for x,z in reversed(arc[1:])]+arc
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    skin=bm.verts.layers.deform.active
    uv=bm.loops.layers.uv.active
    group=obj.vertex_groups['Head'].index
    previous=None
    def face(vs,col):
        f=bm.faces.new(vs)
        tile=COLORS.index(col)
        for l,(u,v) in zip(f.loops,[(2,2),(26,2),(26,20),(2,20),(2,9),(4,5),(6,3),(5,2)]):
            l[uv].uv=((32*(tile%4)+u)/128,(32*(tile//4)+v)/128)
    for i,(x,z) in enumerate(path):
        a=path[max(0,i-1)]; b=path[min(len(path)-1,i+1)]
        normal=V((a[1]-b[1],0,b[0]-a[0])).normalized()
        ring=[]
        for dy,r in ((-.023,-.005),(.023,-.005),(.024,.002),(.021,.006),
                     (.015,.008),(-.015,.008),(-.021,.006),(-.024,.002)):
            v=bm.verts.new(V((x,.009+dy,z))+normal*r)
            v[skin][group]=1
            ring.append(v)
        if previous:
            for j in range(8):
                k=(j+1)%8
                face((previous[j],previous[k],ring[k],ring[j]),'orange' if j in (3,4,5) else 'rubber')
        else: face(ring[::-1],'rubber')
        previous=ring
    face(previous,'rubber')
    # Lengthen the neck into the existing collar, keeping the face and helmet together.
    for v in bm.verts:
        v.co.z+=.025*max(0,min(1,(v.co.z-1.326)/.085))
    bm.normal_update()
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def lower_body(obj,rig):
    g=Surface()
    seam={}
    tops={}
    for side,sign in (('L',1),('R',-1)):
        thigh='Thigh.'+side; shin='Shin.'+side; foot='Boot.'+side
        x=rig.data.bones[foot].head_local.x
        # Continuous cuff-to-crotch fabric. Knee rings share vertices and blend weights.
        # Last column is the shin influence. Everything above the crotch uses Hips.
        profile=[(.155,.103,.008,.044,.043,1),(.209,.102,.005,.052,.052,1),
                 (.248,.101,0,.057,.055,1),(.313,.101,0,.063,.067,1),
                 (.387,.1,-.008,.069,.071,1),(.447,.097,-.020,.062,.067,.90),
                 (.486,.096,-.024,.063,.068,.56),(.518,.095,-.021,.068,.074,.23),
                 (.566,.094,-.012,.070,.075,0),(.65,.093,-.005,.078,.082,0),
                 (.735,.092,.002,.086,.09,0),(.784,.089,.003,.085,.095,0),
                 (.837,0,.004,.169,.102,0)]
        prev=None
        for j,(z,cx,cy,rx,ry,knee) in enumerate(profile):
            ring=[]
            for i in range(12):
                theta=2*pi*i/12
                px=cx+rx*sin(theta)
                pz=z
                w={key:value for key,value in ((shin,knee),(thigh,1-knee)) if value}
                if j==len(profile)-2:
                    w={thigh:.78,'Hips':.22}
                if j==len(profile)-1:
                    px=max(0,px)
                    pz-=.047*max(0,-sin(theta))
                    shared=(i==0 or i>=6)
                    w={'Hips':1} if shared else {'Hips':.76,thigh:.24}
                    if shared and i in seam:
                        ring.append(seam[i]); continue
                v=g.vertex((px*sign,cy-ry*cos(theta),pz),w)
                if j==len(profile)-1 and shared: seam[i]=v
                ring.append(v)
            if prev:g.bridge(prev,ring,'fabric',reverse=sign<0)
            else:g.face(ring if sign<0 else ring[::-1],'fabric')
            prev=ring
        tops[side]=ring

        def gear(rows,col):
            last=None
            for z,cx,cy,rx,ry in rows:
                verts=[g.vertex((cx+rx*sin(2*pi*i/12),cy-ry*cos(2*pi*i/12),z),{shin:1}) for i in range(12)]
                if last:g.bridge(last,verts,col)
                else:g.face(verts[::-1],col)
                last=verts
            g.face(last,col)
        # A shallow, faceted kneecap cup with an inset face, clear of the fabric.
        gear([(.424,sign*.096,-.064,.039,.035),(.445,sign*.096,-.066,.057,.046),
              (.503,sign*.096,-.063,.064,.057),(.526,sign*.096,-.057,.048,.047)],'rubber')
        gear([(.443,sign*.096,-.100,.031,.011),(.460,sign*.096,-.101,.046,.016),
              (.505,sign*.096,-.100,.049,.022),(.516,sign*.096,-.094,.039,.019)],'plate')

        # The shorter shin guard follows the calf surface. The front marking is
        # an inlaid face on the guard, so it cannot intersect a second overlay.
        strips=[]
        for z,half,back in ((.235,.037,-.056),(.256,.045,-.062),(.289,.048,-.065),(.368,.044,-.073)):
            row=[]
            for u in (-1,-.52,-.2,.22,.52,1):
                row.append(g.vertex((x+u*half,back-.009+.017*u*u,z),{shin:1}))
            strips.append(row)
        for j,(lower,upper) in enumerate(zip(strips,strips[1:])):
            for k in range(5):
                color='orange' if j==1 and k==2 else 'plate' if k in (1,2,3) else 'navy'
                g.face((lower[k],lower[k+1],upper[k+1],upper[k]),color)

        # Last contours run around the toe box, ball, waist and heel. The welt, vamp
        # and heel counter share their edges. No second toe shell crosses the leather.
        last_shape=[(0,-1),(.58,-.97),(.83,-.77),(.98,-.42),(1,-.1),(.85,.32),
                    (.85,.77),(.57,1),(-.61,1),(-.88,.77),(-.85,.32),
                    (-1,-.16),(-.96,-.47),(-.8,-.81),(-.48,-.99)]
        prev=None
        for z,width,front,heel,shin_weight,col in [
                (.001,.052,-.148,.056,0,'rubber'),(.009,.057,-.156,.059,0,'rubber'),
                (.025,.057,-.156,.059,0,'rubber'),(.031,.056,-.155,.058,0,'strap'),
                (.037,.054,-.151,.057,0,'black'),(.057,.054,-.147,.055,0,'strap'),
                (.073,.053,-.132,.054,0,'strap'),(.093,.051,-.098,.053,0,'strap'),
                (.119,.048,-.065,.053,.08,'strap'),(.148,.048,-.047,.054,.52,'rubber'),
                (.177,.053,-.046,.056,.9,'strap'),(.192,.052,-.044,.057,1,'rubber')]:
            ring=[]
            for u,v in last_shape:
                y=(front if v<0 else heel)*abs(v)
                weights={key:w for key,w in ((foot,1-shin_weight),(shin,shin_weight)) if w}
                ring.append(g.vertex((x+sign*u*width,y,z),weights))
            if prev:g.bridge(prev,ring,col,reverse=sign<0)
            else:g.face(ring[::-1] if sign>0 else ring,'rubber')
            prev=ring
        inner=[g.vertex((x+sign*u*.046,.006+v*.044,.184),{shin:1}) for u,v in last_shape]
        g.bridge(prev,inner,'rubber',reverse=sign<0)
        # Two broad, low-profile instep straps lean back into the tongue.
        for y,z in ((-.078,.098),(-.061,.109)):
            strip=[]
            for u,dz in ((-.041,-.012),(-.025,0),(.025,0),(.041,-.012)):
                strip.append([g.vertex((x+u,y+dy,z+dz+dy*.52),{foot:1}) for dy in (-.006,.006)])
            for j in range(3):g.face((strip[j][0],strip[j+1][0],strip[j+1][1],strip[j][1]),'khaki')
    rim=tops['L'][:7]+tops['R'][5:0:-1]
    for z,rx,ry in ((.872,.158,.109),(.91,.149,.111)):
        upper=[g.vertex((rx*sin(2*pi*i/12),.004-ry*cos(2*pi*i/12),z),{'Hips':1}) for i in range(12)]
        g.bridge(rim,upper,'fabric')
        rim=upper
    g.face(rim,'fabric')
    # Preserve the two original thigh utility pockets and their flap geometry.
    bm=bmesh.new()
    bm.from_mesh(obj.data)
    deform=bm.verts.layers.deform.active
    uv=bm.loops.layers.uv.active
    for group in islands(bm):
        bone=obj.vertex_groups[next(iter(group[0][deform].keys()))].name
        if not bone.startswith('Thigh.') or len(group)!=32:continue
        ids={v:g.vertex(v.co,{bone:1}) for v in group}
        for f in sorted({f for v in group for f in v.link_faces},key=lambda f:f.index):
            u,v=f.loops[0][uv].uv
            g.face([ids[v] for v in f.verts],COLORS[int(u*4)+4*int(v*4)])
    bm.free()
    g.finish(obj)


def clearance(arms,vest):
    def tailor_arm(bm,verts,c,col):
        deform=bm.verts.layers.deform.active
        bone=arms.vertex_groups[next(iter(verts[0][deform].keys()))].name
        if bone.startswith('Hand.'):
            wrist=bpy.data.objects['ReconRig'].data.bones[bone].head_local
            for v in verts:
                d=v.co-wrist
                v.co=wrist+V((d.x*.84,d.y*.61-.023,d.z*.71+.003))
        elif bone.startswith('Forearm.'):
            # Taper the gauntlet into the smaller glove, leaving the cuff at the elbow full.
            b=bpy.data.objects['ReconRig'].data.bones[bone]
            axis=b.tail_local-b.head_local
            for v in verts:
                t=max(0,min(1,(v.co-b.head_local).dot(axis)/axis.length_squared))
                center=b.head_local+axis*t
                v.co=center+(v.co-center)*(1-.18*t)
                side=-1 if bone.endswith('.R') else 1
                v.co.x+=side*(.013+.027*sin(pi*t)+.013*t)
                v.co.y-=.016+.005*t*t
                if side>0:
                    # Flatten the inner elbow gusset where the support elbow folds
                    # back past the carrier during the one-handed transfer.
                    elbow=max(0,1-t/.48)
                    v.co+=(center-v.co)*(.20*elbow)
                    v.co.x+=.026*elbow
                    v.co.y-=.023*elbow
    edit_parts(arms,tailor_arm)
    def tailor_vest(bm,verts,c,col):
        # Offset the front pouch bank around the left ribs, clearing the grip-side pocket.
        if c.y<-.14 and 1.078<c.z<1.232 and abs(c.x)<.11 and abs(c.x)>.012:
            for v in verts:
                v.co.x=.046+v.co.x*.82
                v.co.y+=-.023+.013*max(0,v.co.x/.15)
                v.co.z+=.073
        # Profile the carrier and jacket around the inside of the bent wrist.
        for v in verts:
            # Give the fitted waist some taper under the rigid chest plate.
            waist=max(0,min(1,(v.co.z-.94)/.09,(1.225-v.co.z)/.10))
            v.co.x*=1-waist*(.34 if v.co.x<0 else .27)
            if v.co.y<0 and 1.035<v.co.z<1.316:
                influence=max(0,min(1,(.035-v.co.x)/.075))
                v.co.y+=(.030+.009*influence)*min(1,-v.co.y/.105)
    edit_parts(vest,tailor_vest)


def fit():
    rig=bpy.data.objects['ReconRig']
    if rig.data.get('navy_mesh_fit'):return
    lower_body(bpy.data.objects['Trousers and deck boots'],rig)
    headset(bpy.data.objects['Helmet and respirator'])
    clearance(bpy.data.objects['Sleeves and gauntlets'],bpy.data.objects['Plate carrier'])
    rig.data['navy_mesh_fit']=1

if __name__=='__main__':
    src=Path(bpy.data.filepath)
    if src.name!='NavySoldier_Review.blend':raise ValueError('Open the Navy review source')
    fit()
    rig=bpy.data.objects['ReconRig']
    gun=bpy.data.objects['NavyServiceRifle']
    fbx=Path(__file__).resolve().parents[3]/'CargoSquad/Assets/_CargoSquad/Characters/Survivors/NavySoldier/Models/NavySoldier_Review.fbx'
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(src),compress=True)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in [rig]+[o for o in rig.children if o!=gun]:obj.select_set(True)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,axis_forward='Z',axis_up='Y',apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,use_triangles=True,bake_anim=True,bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=True,bake_anim_simplify_factor=.05,path_mode='STRIP')
