"""Fit the Heavy's existing equipment in place. Run in Blender on HeavySoldier_Review.blend."""
from math import cos, sin, pi, radians
from pathlib import Path
import bpy
import bmesh
from mathutils import Matrix, Vector

V = Vector
SWATCH = {'olive':0,'steel':2,'silver':3,'cloth':4,'canvas':5,'web':6,'leather':7,
          'glove':9,'rubber':10,'orange':12,'brass':13,'red':14}

def islands(bm):
    remaining=set(bm.verts)
    while remaining:
        todo=[remaining.pop()]
        group=[]
        while todo:
            v=todo.pop()
            group.append(v)
            for edge in v.link_edges:
                other=edge.other_vert(v)
                if other in remaining:
                    remaining.remove(other)
                    todo.append(other)
        lo=V([min(v.co[k] for v in group) for k in range(3)])
        hi=V([max(v.co[k] for v in group) for k in range(3)])
        yield group,(lo+hi)*.5,hi-lo

class Part:
    """Closed faceted ring lofts, UV-mapped into Heavy's existing pixel atlas."""
    def __init__(self,name,bone,replace=False):
        self.obj=bpy.data.objects[name]
        self.bm=bmesh.new()
        self.bm.from_mesh(self.obj.data)
        if replace: bmesh.ops.delete(self.bm,geom=list(self.bm.verts),context='VERTS')
        self.uv=self.bm.loops.layers.uv.verify()
        self.deform=self.bm.verts.layers.deform.verify()
        self.weights={self.obj.vertex_groups[bone].index:1}
        self.orient=lambda p:V(p)
    def loft(self,rows,color):
        rings=[]
        for row in rows:
            ring=[]
            for p in row:
                v=self.bm.verts.new(self.orient(p))
                for i,w in self.weights.items():v[self.deform][i]=w
                ring.append(v)
            rings.append(ring)
        fs=[list(reversed(rings[0]))]
        for a,b in zip(rings,rings[1:]):
            for i in range(len(a)):
                j=(i+1)%len(a)
                fs.append([a[i],a[j],b[j],b[i]])
        fs.append(rings[-1])
        tile=SWATCH[color]
        for vs in fs:
            f=self.bm.faces.new(vs)
            f.normal_update()
            a,b=[(1,2),(0,2),(0,1)][max(range(3),key=lambda k:abs(f.normal[k]))]
            x=min(v.co[a] for v in vs);y=min(v.co[b] for v in vs)
            factor=min(190,28/max(.0001,max(max(v.co[a]-x,v.co[b]-y) for v in vs)))
            for loop in f.loops:
                v=loop.vert.co
                loop[self.uv].uv=((tile%8*32+2+(v[a]-x)*factor)/256,(tile//8*32+2+(v[b]-y)*factor)/128)
        bmesh.ops.recalc_face_normals(self.bm,faces=[self.bm.faces.get(vs) for vs in fs])
    def oval(self,rows,color,n=12):
        self.loft([[(x+rx*cos(2*pi*i/n),y+ry*sin(2*pi*i/n),z) for i in range(n)] for x,y,z,rx,ry in rows],color)
    def plate(self,x,y,z,w,h,depth,color):
        profile=[(-.65,-1),(.65,-1),(1,-.58),(1,.55),(.67,1),(-.67,1),(-1,.55),(-1,-.58)]
        self.loft([[(x+u*w*.5*s,y-d,z+v*h*.5*s) for u,v in profile]
                   for d,s in [(0,.87),(depth*.38,1),(depth*.82,.89),(depth,.65)]],color)
    def tube(self,path,radii,color,n=9):
        path=list(map(V,path))
        rows=[]
        for i,(p,r) in enumerate(zip(path,radii)):
            axis=(path[min(i+1,len(path)-1)]-path[max(0,i-1)]).normalized()
            guide=V((0,1,0)) if abs(axis.y)<.85 else V((1,0,0))
            a=axis.cross(guide).normalized();b=axis.cross(a)
            rows.append([p+r*(a*cos(j*2*pi/n)+b*sin(j*2*pi/n)) for j in range(n)])
        self.loft(rows,color)
    def done(self):
        self.bm.to_mesh(self.obj.data)
        self.bm.free()
        self.obj.data.update()

def bracer(side,sign):
    part=Part('Bracer_'+side,'Forearm.'+side)
    for group,c,size in islands(part.bm):
        # The side case, its fasteners and elbow backing had a full cuff's silhouette.
        if sign*c.x>.347 and .88<c.z<1.035:
            pivot=V((sign*.369,-.004,.960))
            for v in group:
                d=v.co-pivot
                v.co=pivot+V((d.x*.57-sign*.020,d.y*.67,d.z*.68))
        elif c.z>1.04 and c.y>.055:
            pivot=V((sign*.274,.071,1.059))
            for v in group:
                d=v.co-pivot
                v.co=pivot+V((d.x*.78,d.y*.68-.011,d.z*.76))
        else:
            for v in group:
                mid=sign*(.292-(v.co.z-.92)*.115)
                v.co.x=mid+(v.co.x-mid)*.93
                v.co.y*=.92
    part.done()

def glove(rig,side,sign):
    part=Part('Glove_'+side,'Hand.'+side,True)
    wrist=rig.data.bones['Hand.'+side].head_local
    roll=Matrix.Rotation(radians(-91 if side=='L' else 0),3,'X')
    part.orient=lambda p:wrist+roll@V((sign*p[0],p[1],p[2]))
    # A narrow wrist flares into a single padded palm and the connected finger roots.
    part.oval([(0,0,.015,.028,.032),(0,0,.005,.032,.036),
               (.003,-.004,-.020,.029,.036),(.006,-.008,-.046,.028,.043),
               (.005,-.008,-.064,.026,.040),(.002,-.007,-.072,.022,.033)],'glove')
    part.oval([(0,0,.014,.030,.034),(0,0,.006,.034,.038),(0,0,-.003,.031,.037)],'leather')
    for i in range(4):
        y=-.039+i*.020
        tip=.010*abs(i-1.2)
        part.tube([(.013,y,-.057),(.019,y,-.071),(.012,y,-.088+tip*.4),
                   (-.005,y,-.099+tip),(-.020,y,-.094+tip),(-.026,y,-.082+tip)],
                  [.012,.012,.011,.010,.009,.007],'glove',8)
        part.tube([(.022,y,-.062),(.026,y,-.073),(.020,y,-.080+tip*.35)],
                  [.008,.009,.007],'leather',7)
    part.tube([(-.004,-.031,-.027),(-.012,-.046,-.040),(-.024,-.051,-.054),
               (-.032,-.043,-.063),(-.031,-.032,-.067)],[.016,.015,.013,.011,.009],'glove')
    part.done()

def chest():
    part=Part('Vest','Chest')
    remove=[]
    for group,c,size in islands(part.bm):
        small_front=c.y<-.142 and 1.154<c.z<1.274 and size.x<.19
        web_row=abs(c.x)<.02 and c.y<-.142 and size.x>.25 and size.z<.024
        if small_front or web_row:
            remove+=group
        elif abs(c.x)<.155 and c.y<-.145 and c.z<1.112:
            # Seat the two lower utility pouches inside the silhouette of the plate.
            mid=V((.083 if c.x>0 else -.083,-.151,1.041))
            for v in group:
                d=v.co-mid
                v.co=mid+V((d.x*.88,d.y*.77,d.z*.83))
    bmesh.ops.delete(part.bm,geom=remove,context='VERTS')
    part.plate(-.083,-.142,1.211,.119,.102,.029,'canvas')
    part.plate(-.083,-.163,1.230,.115,.048,.017,'web')
    part.plate(-.083,-.176,1.216,.022,.017,.007,'brass')
    part.plate(.073,-.141,1.209,.162,.105,.020,'leather')
    for x in (.025,.073,.121):
        part.tube([(x,-.168,1.172),(x,-.168,1.234)],[.014,.014],'red',12)
        part.tube([(x,-.168,1.231),(x,-.168,1.246)],[.015,.016],'brass',12)
        part.tube([(x,-.168,1.184),(x,-.168,1.201)],[.015,.015],'canvas',12)
    part.done()

def knee(side,sign):
    part=Part('LegArmor_'+side,'Shin.'+side)
    remove=[]
    for group,c,size in islands(part.bm):
        if c.y<-.080 and c.z>.448: remove+=group
        elif .423<c.z<.44 and c.y<-.09:
            # Lower the overlapping top lip of the existing shin plate.
            for v in group:v.co.z-=.012
    bmesh.ops.delete(part.bm,geom=remove,context='VERTS')
    # Retain the strap on the calf. The patellar shell follows a little of the thigh bend.
    thigh=part.obj.vertex_groups.get('Thigh.'+side) or part.obj.vertex_groups.new(name='Thigh.'+side)
    part.weights={part.obj.vertex_groups['Shin.'+side].index:.83,thigh.index:.17}
    x=.143*sign
    part.plate(x,-.102,.508,.180,.168,.038,'rubber')
    part.plate(x,-.127,.512,.161,.146,.040,'olive')
    part.plate(x,-.158,.518,.117,.088,.014,'olive')
    for dx in (-.054,.054):
        part.tube([(x+dx,-.147,.547),(x+dx,-.156,.547)],[.0055,.0055],'brass',7)
    part.done()

def respirator():
    part=Part('Respirator','Head',True)
    part.oval([(0,-.064,1.385,.034,.038),(0,-.078,1.399,.060,.046),
               (0,-.092,1.434,.081,.051),(0,-.092,1.460,.074,.044),
               (0,-.089,1.482,.043,.033),(0,-.092,1.494,.024,.024)],'rubber')
    part.plate(0,-.119,1.435,.114,.091,.030,'steel')
    part.plate(0,-.146,1.433,.055,.054,.008,'rubber')
    for j,width in enumerate((.028,.037,.029)):
        part.plate(0,-.151,1.423+.010*j,width,.005,.004,'silver')
    for s in (-1,1):
        part.tube([(s*.058,-.087,1.451),(s*.084,-.043,1.459),(s*.094,.012,1.471),(s*.082,.058,1.470)],
                  [.010,.009,.009,.008],'leather',7)
        axis=V((s*.63,-.77,-.08)).normalized()
        p=V((s*.062,-.104,1.429))
        part.tube([p,p+axis*.013,p+axis*.033,p+axis*.038],[.033,.036,.034,.030],'steel',12)
        part.tube([p+axis*.024,p+axis*.029],[.035,.035],'olive',12)
        part.tube([p+axis*.038,p+axis*.040],[.024,.023],'rubber',12)
    part.done()

def refine(rig):
    if rig.get('heavy_equipment_fit'):return
    for side,sign in [('R',-1),('L',1)]:
        bracer(side,sign)
        glove(rig,side,sign)
        knee(side,sign)
    chest()
    respirator()
    # Two centreline markers, in grip-space metres, measured on the authored barrel.
    bpy.data.objects['MuzzlePoint'].location=(0,-.745*.63,.086*.84+.008)
    bpy.data.objects['BoreRear'].location=(0,-.19*.63,.086*.84+.008)
    rig['heavy_equipment_fit']=1

if __name__=='__main__':
    source=Path(bpy.data.filepath)
    if source.name!='HeavySoldier_Review.blend':raise ValueError('Open the Heavy review source')
    rig=bpy.data.objects['ReconRig']
    refine(rig)
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(source),compress=True)
    gun=bpy.data.objects['HeavyTacticalShotgun']
    gun.parent=None
    gun.matrix_world=Matrix.Identity(4)
    art=Path(__file__).resolve().parents[3]/'CargoSquad/Assets/_CargoSquad/Characters/Survivors/Heavy'
    for name,objects,anim in [('HeavyTacticalShotgun',[gun,*gun.children],False),('HeavySoldier_Review',[rig,*rig.children],True)]:
        bpy.ops.object.select_all(action='DESELECT')
        for obj in objects:obj.select_set(True)
        bpy.context.view_layer.objects.active=objects[0]
        bpy.ops.export_scene.fbx(filepath=str(art/('Models' if anim else 'Weapons')/(name+'.fbx')),use_selection=True,axis_forward='Z',axis_up='Y',
            apply_scale_options='FBX_SCALE_ALL',add_leaf_bones=False,use_triangles=True,bake_anim=anim,
            bake_anim_use_all_bones=True,bake_anim_use_nla_strips=False,bake_anim_use_all_actions=anim,
            bake_anim_simplify_factor=.05,path_mode='STRIP')
