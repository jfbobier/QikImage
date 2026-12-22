using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace Photos.Tests
{
    // Writes small HEIF files box by box. The payloads are placeholders: the
    // rotation code moves bytes and edits properties without decoding them.
    internal sealed class HeifFile
    {
        sealed class Item { public int Id; public int[] Properties; public byte[] Payload; }
        readonly List<Item> items=new List<Item>();
        readonly List<(string Type,byte[] Box)> properties=new List<(string,byte[])>();
        readonly List<(string Type,int From,int[] To)> references=new List<(string,int,int[])>();
        readonly List<(string Type,int Id,int[] Entities)> groups=new List<(string,int,int[])>();
        readonly Dictionary<int,string> types=new Dictionary<int,string>();
        public int Primary=1;
        public bool MediaFirst;
        public bool Movie;

        int Property(string type,byte[] box) { properties.Add((type,box)); return properties.Count; }
        public int Size(int width,int height) => Property("ispe",Full("ispe",0,0,U32(width),U32(height)));
        public int Rotation(int angle) => Property("irot",Box("irot",U8(angle)));
        public int Mirror(int axis) => Property("imir",Box("imir",U8(axis)));
        public int Crop() => Property("clap",Box("clap",U32(1),U32(1),U32(1),U32(1),U32(0),U32(1),U32(0),U32(1)));

        public void Add(int id,params int[] associated)
        {
            var payload=Enumerable.Range(0,24).Select(i=>(byte)(id*31+i)).ToArray();
            items.Add(new Item { Id=id,Properties=associated,Payload=payload });
        }
        public void Reference(string type,int from,params int[] to) => references.Add((type,from,to));
        public void Type(int id,string type) => types[id]=type;
        public void Group(string type,int id,params int[] entities) => groups.Add((type,id,entities));

        public byte[] Build()
        {
            byte[] ftyp=Box("ftyp",Ascii("heic"),U32(0),Ascii("mif1"),Ascii("heic"));
            byte[] mdat=Box("mdat",items.SelectMany(i=>i.Payload).ToArray());
            byte[] movie=Movie ? Box("moov") : new byte[0];
            if (MediaFirst) return Cat(ftyp,mdat,Meta(ftyp.Length),movie);
            int metaLength=Meta(0).Length;
            return Cat(ftyp,Meta(ftyp.Length+metaLength),mdat,movie);
        }

        byte[] Meta(int mediaStart)
        {
            var iloc=new List<byte[]>{U8(0x44),U8(0),U16(items.Count)};
            int at=mediaStart+8;
            foreach (var i in items)
            {
                iloc.Add(Cat(U16(i.Id),U16(0),U16(1),U32(at),U32(i.Payload.Length)));
                at+=i.Payload.Length;
            }
            var ipma=new List<byte[]>{U32(items.Count)};
            foreach (var i in items)
            {
                ipma.Add(U16(i.Id));
                ipma.Add(U8(i.Properties.Length));
                foreach (int p in i.Properties)
                    ipma.Add(U8(p|(properties[p-1].Type=="ispe" ? 0 : 0x80)));
            }
            var children=new List<byte[]>
            {
                Full("hdlr",0,0,U32(0),Ascii("pict"),U32(0),U32(0),U32(0),U8(0)),
                Full("pitm",0,0,U16(Primary)),
                Full("iloc",0,0,iloc.ToArray())
            };
            var info=new List<byte[]>{U16(items.Count)};
            info.AddRange(items.Select(i=>Full("infe",2,0,U16(i.Id),U16(0),
                Ascii(types.TryGetValue(i.Id,out string type) ? type : "hvc1"),U8(0))));
            children.Add(Full("iinf",0,0,info.ToArray()));
            if (references.Count>0)
                children.Add(Full("iref",0,0,references.Select(r=>
                    Box(r.Type,U16(r.From),U16(r.To.Length),Cat(r.To.Select(U16).ToArray()))).ToArray()));
            children.Add(Box("iprp",Box("ipco",properties.Select(p=>p.Box).ToArray()),Full("ipma",0,0,ipma.ToArray())));
            if (groups.Count>0)
                children.Add(Box("grpl",groups.Select(g=>
                    Full(g.Type,0,0,U32(g.Id),U32(g.Entities.Length),Cat(g.Entities.Select(U32).ToArray()))).ToArray()));
            return Full("meta",0,0,children.ToArray());
        }

        static byte[] U8(int v) => new[]{(byte)v};
        static byte[] U16(int v) => new[]{(byte)(v>>8),(byte)v};
        static byte[] U32(int v) => new[]{(byte)(v>>24),(byte)(v>>16),(byte)(v>>8),(byte)v};
        static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);
        static byte[] Cat(params byte[][] parts) => parts.SelectMany(p=>p).ToArray();
        static byte[] Box(string type,params byte[][] body)
        {
            var content=Cat(body);
            return Cat(U32(8+content.Length),Ascii(type),content);
        }
        static byte[] Full(string type,int version,int flags,params byte[][] body) =>
            Box(type,Cat(U8(version),U8(flags>>16),U8(flags>>8),U8(flags)),Cat(body));
    }

    // Reads back the parts of a HEIF file that the rotation code may change.
    internal sealed class HeifView
    {
        readonly byte[] data;
        readonly List<(string Type,int Angle)> properties=new List<(string,int)>();
        readonly Dictionary<int,List<(int Index,bool Essential)>> associations=new Dictionary<int,List<(int,bool)>>();
        readonly Dictionary<int,(int Offset,int Length)> extents=new Dictionary<int,(int,int)>();

        public HeifView(byte[] file)
        {
            data=file;
            foreach (var box in Children(0,file.Length))
                if (box.Type=="meta") Meta(box.Body+4,box.End);
        }

        public int PropertyCount => properties.Count;

        public int? Angle(int item)
        {
            int index=RotationProperty(item);
            return index==0 ? (int?)null : properties[index-1].Angle;
        }

        public int RotationProperty(int item)
        {
            var rotations=associations[item].Where(a=>a.Index>0 && properties[a.Index-1].Type=="irot").ToList();
            Assert.That(rotations.Count,Is.LessThanOrEqualTo(1),"irot associations of item "+item);
            return rotations.Count==0 ? 0 : rotations[0].Index;
        }

        public bool RotationIsEssential(int item) =>
            associations[item].Single(a=>a.Index==RotationProperty(item)).Essential;

        public byte[] Payload(int item)
        {
            var (offset,length)=extents[item];
            return data.Skip(offset).Take(length).ToArray();
        }

        IEnumerable<(string Type,int Body,int End)> Children(int from,int to)
        {
            int at=from;
            while (at<to)
            {
                int size=Number(at,4);
                Assert.That(size,Is.GreaterThanOrEqualTo(8),"box size at "+at);
                yield return (Encoding.ASCII.GetString(data,at+4,4),at+8,at+size);
                at+=size;
            }
            Assert.That(at,Is.EqualTo(to),"boxes fill their parent exactly");
        }

        void Meta(int from,int to)
        {
            foreach (var box in Children(from,to))
            {
                if (box.Type=="iloc")
                {
                    Assert.That(data[box.Body],Is.EqualTo(0),"iloc version");
                    int count=Number(box.Body+6,2),at=box.Body+8;
                    for (int i=0;i<count;i++,at+=14)
                    {
                        Assert.That(Number(at+4,2),Is.EqualTo(1),"extent count");
                        extents[Number(at,2)]=(Number(at+6,4),Number(at+10,4));
                    }
                }
                if (box.Type!="iprp") continue;
                foreach (var part in Children(box.Body,box.End))
                {
                    if (part.Type=="ipco")
                        foreach (var p in Children(part.Body,part.End))
                            properties.Add((p.Type,p.Type=="irot" ? data[p.Body]&3 : -1));
                    if (part.Type!="ipma") continue;
                    int version=data[part.Body],flags=Number(part.Body+1,3),entries=Number(part.Body+4,4),at=part.Body+8;
                    for (int i=0;i<entries;i++)
                    {
                        int width=version==0 ? 2 : 4,item=Number(at,width);
                        at+=width;
                        int n=data[at++];
                        var list=new List<(int,bool)>();
                        for (int j=0;j<n;j++)
                        {
                            int v=(flags&1)!=0 ? Number(at,2) : data[at];
                            at+=(flags&1)!=0 ? 2 : 1;
                            int essential=(flags&1)!=0 ? 0x8000 : 0x80;
                            list.Add((v&(essential-1),(v&essential)!=0));
                        }
                        associations[item]=list;
                    }
                }
            }
        }

        int Number(int at,int width)
        {
            int v=0;
            for (int i=0;i<width;i++) v=v<<8|data[at+i];
            return v;
        }
    }
}
