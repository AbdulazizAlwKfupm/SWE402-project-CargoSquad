using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
namespace CargoSquad.UI
{
    /// <summary>Sharp, local PlayStation-style button artwork used by inline TMP prompts. No font glyph dependency.</summary>
    public static class ControllerButtonSprites
    {
        static TMP_SpriteAsset asset;
        public static TMP_SpriteAsset Asset {get{if(!asset)Build();return asset;}}
        static void Build()
        {
            const int cell=96,columns=4;string[] names={"Cross","Circle","Square","Triangle","L1","R2","L2","Options","DpadUp","DpadRight","DpadDown","DpadLeft"};
            var texture=new Texture2D(cell*columns,cell*3,TextureFormat.RGBA32,false){name="Controller button atlas",filterMode=FilterMode.Bilinear,hideFlags=HideFlags.HideAndDontSave};var pixels=new Color[texture.width*texture.height];
            asset=ScriptableObject.CreateInstance<TMP_SpriteAsset>();asset.name="ControllerButtons";JsonUtility.FromJsonOverwrite("{\"m_Version\":\"1.1.0\"}",asset);asset.hideFlags=HideFlags.HideAndDontSave;asset.spriteSheet=texture;
            asset.spriteGlyphTable.Clear();asset.spriteCharacterTable.Clear();
            for(int n=0;n<names.Length;n++)
            {
                var segments=new List<(Vector2,Vector2)>();void Line(float x,float y,float xx,float yy)=>segments.Add((new Vector2(x,y),new Vector2(xx,yy)));
                void Circle(float radius){for(int a=0;a<48;a++){float t=a*Mathf.PI/24,tt=(a+1)*Mathf.PI/24;Line(48+Mathf.Cos(t)*radius,48+Mathf.Sin(t)*radius,48+Mathf.Cos(tt)*radius,48+Mathf.Sin(tt)*radius);}}
                Color ink=new Color(.85f,.95f,1);
                if(n<4){Circle(39);if(n==0){ink=new Color(.4f,.7f,1);Line(28,28,68,68);Line(28,68,68,28);}if(n==1){ink=new Color(1,.4f,.5f);Circle(24);}if(n==2){ink=new Color(1,.55f,.9f);Line(25,25,71,25);Line(71,25,71,71);Line(71,71,25,71);Line(25,71,25,25);}if(n==3){ink=new Color(.3f,1,.7f);Line(22,26,74,26);Line(74,26,48,73);Line(48,73,22,26);}}
                else if(n<8)
                {
                    Line(8,18,88,18);Line(88,18,88,78);Line(88,78,8,78);Line(8,78,8,18);
                    if(n==7){Line(27,35,69,35);Line(27,48,69,48);Line(27,61,69,61);}
                    else
                    {
                        Line(24,65,24,32);Line(24,32,43,32);
                        if(n==5){Line(24,48,43,48);Line(43,48,43,65);Line(43,65,24,65);Line(34,48,44,32);}
                        if(n==4){Line(58,57,65,65);Line(65,65,65,32);Line(57,32,74,32);}
                        else{Line(56,65,74,65);Line(74,65,74,49);Line(74,49,56,49);Line(56,49,56,32);Line(56,32,75,32);}
                    }
                }
                else
                {
                    Circle(39);var direction=n==8?Vector2.up:n==9?Vector2.right:n==10?Vector2.down:Vector2.left;var side=new Vector2(-direction.y,direction.x);Vector2 tip=new Vector2(48,48)+direction*26,tail=new Vector2(48,48)-direction*22;
                    segments.Add((tail,tip));segments.Add((tip,tip-direction*18+side*17));segments.Add((tip,tip-direction*18-side*17));
                }
                int ox=n%columns*cell,oy=n/columns*cell;
                for(int y=0;y<cell;y++)for(int x=0;x<cell;x++)
                {
                    Vector2 point=new Vector2(x+.5f,y+.5f);float distance=1000;
                    foreach(var seg in segments){Vector2 delta=seg.Item2-seg.Item1;float t=Mathf.Clamp01(Vector2.Dot(point-seg.Item1,delta)/delta.sqrMagnitude);distance=Mathf.Min(distance,Vector2.Distance(point,seg.Item1+delta*t));}
                    var color=ink;color.a=Mathf.Clamp01(3.3f-distance);pixels[(oy+y)*texture.width+ox+x]=color;
                }
                var glyph=new TMP_SpriteGlyph{index=(uint)n,glyphRect=new GlyphRect(ox,oy,cell,cell),metrics=new GlyphMetrics(cell,cell,0,80,cell),scale=1};asset.spriteGlyphTable.Add(glyph);
                asset.spriteCharacterTable.Add(new TMP_SpriteCharacter((uint)(0xE000+n),asset,glyph){name=names[n],scale=1});
            }
            texture.SetPixels(pixels);texture.Apply(false,true);asset.material=new Material(Shader.Find("TextMeshPro/Sprite")){hideFlags=HideFlags.HideAndDontSave};asset.material.mainTexture=texture;asset.UpdateLookupTables();
        }
    }
}
