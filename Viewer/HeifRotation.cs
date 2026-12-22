using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using static Photos.Locale;

namespace Photos
{
    // Rewrite only still-image item properties and the positions of moved extents.
    // The compressed image, depth/gain maps and other mdat payloads are copied verbatim.
    internal static class HeifRotation
    {
        static void Require(bool condition)
        {
            if (!condition) throw new InvalidDataException(T("HeifFail"));
        }

        sealed class Reader
        {
            public readonly byte[] Data;
            public readonly int End;
            public int At;
            public Reader(byte[] data,int start,int end) { Data=data; At=start; End=end; }
            public int Read(int bytes)
            {
                Require(bytes>=0 && bytes<=8 && bytes<=End-At);
                long result=0;
                for(int i=0;i<bytes;i++)
                {
                    result=result*256+Data[At++];
                    Require(result<=int.MaxValue);
                }
                return (int)result;
            }
            public int Version()
            {
                int version=Read(1);
                Require(Read(3)==0);
                return version;
            }
        }
        static void Put(byte[] data,int start,int width,int value)
        {
            Require(width>=0 && width<=8 && value>=0 && start>=0 && width<=data.Length-start);
            for(int i=width-1;i>=0;--i) { data[start+i]=(byte)value; value>>=8; }
            Require(value==0);
        }
        static void Number(Stream dest,int width,int value)
        {
            byte[] n=new byte[width]; Put(n,0,width,value); dest.Write(n,0,width);
        }
        sealed class Box
        {
            public byte[] Data;
            public int Start,End,Header;
            public string Type;
            public Reader Body() => new Reader(Data,Start+8,End);
            public void Copy(Stream dest) => dest.Write(Data,Start,End-Start);
        }
        static List<Box> Boxes(Reader r)
        {
            var result=new List<Box>();
            while (r.At<r.End)
            {
                int start=r.At,len=r.Read(4);
                Require(result.Count<65535 && r.End-r.At>=4);
                var type=Encoding.ASCII.GetString(r.Data,r.At,4);
                int header=8;
                if (len==1 && type=="mdat")
                {
                    // iPhones normally use an extended 64-bit length for mdat.
                    r.At+=4;
                    len=r.Read(8);
                    header=16;
                    Require(len>=header);
                }
                if (len==0 && type=="mdat") len=r.End-start;
                Require(len>=8 && len<=r.End-start);
                r.At=start+len;
                result.Add(new Box { Data=r.Data,Start=start,End=r.At,Type=type,Header=header });
            }
            return result;
        }
        static Box One(List<Box> list,string type)
        {
            Box result=null;
            foreach (var b in list.Where(b=>b.Type==type)) { Require(result==null); result=b; }
            Require(result!=null); return result;
        }

        // Item types from the item information box. Entries before version 2 carry none.
        static Dictionary<int,string> ItemTypes(List<Box> meta)
        {
            var types=new Dictionary<int,string>();
            foreach (var info in meta.Where(b=>b.Type=="iinf"))
            {
                var r=info.Body();
                int v=r.Version();
                r.Read(v==0?2:4);
                foreach (var entry in Boxes(r).Where(b=>b.Type=="infe"))
                {
                    // The hidden flag may be set, so read the header by hand.
                    var e=entry.Body();
                    int version=e.Read(1); e.Read(3);
                    if (version<2) continue;
                    int id=e.Read(version==2?2:4);
                    e.Read(2);
                    Require(e.End-e.At>=4);
                    types[id]=Encoding.ASCII.GetString(e.Data,e.At,4);
                }
            }
            return types;
        }

        // Turn the primary image with its thumbnails and auxiliary images such as
        // alpha, depth and Apple's HDR gain map, including those of a thumbnail.
        // An ISO 21496-1 tone map ('tmap') derived from them is the preferred HDR
        // rendition, as iPhones write it since iOS 18. Windows takes the orientation
        // from that item, so it turns too, with its gain map input; each tone map is
        // returned with its inputs, which must start at the same angle. Metadata may
        // describe any of them. Refuse any other image that depends on one of them,
        // such as an overlay, since its rendering could keep the old orientation.
        static HashSet<int> LinkedItems(List<Box> meta,int primary,List<int[]> together)
        {
            var types=ItemTypes(meta);
            var links=new List<(string Type,int From,List<int> To)>();
            foreach (var refs in meta.Where(b=>b.Type=="iref"))
            {
                var reader=refs.Body();
                int v=reader.Version(); Require(v<=1);
                int width=2+2*v;
                foreach (var link in Boxes(reader))
                {
                    var r=link.Body(); int from=r.Read(width),count=r.Read(2);
                    var to=new List<int>(count);
                    for(int i=0;i<count;++i) to.Add(r.Read(width));
                    Require(r.At==r.End);
                    links.Add((link.Type,from,to));
                }
            }
            var ids=new HashSet<int>{primary};
            for (bool grew=true;grew;)
            {
                grew=false;
                foreach (var link in links.Where(l=>l.To.Any(ids.Contains)))
                {
                    if (link.Type=="thmb" || link.Type=="auxl")
                    {
                        Require(link.To.Count==1);
                        grew|=ids.Add(link.From);
                    }
                    else if (link.Type=="dimg" && !ids.Contains(link.From) &&
                             types.TryGetValue(link.From,out string type) && type=="tmap")
                    {
                        // The inputs are the base image and the gain map, in that order.
                        Require(link.To.Count==2);
                        ids.Add(link.From);
                        ids.UnionWith(link.To);
                        together.Add(new[]{link.From,link.To[0],link.To[1]});
                        grew=true;
                    }
                }
            }
            foreach (var link in links.Where(l=>l.Type!="cdsc" && !ids.Contains(l.From)))
                Require(!link.To.Any(ids.Contains));
            return ids;
        }

        // Entity groups list alternatives, pyramid levels or stereo pairs that
        // must keep matching orientations. Refuse a group that would be split.
        static void Groups(List<Box> meta,HashSet<int> targets)
        {
            foreach (var list in meta.Where(b=>b.Type=="grpl"))
                foreach (var group in Boxes(list.Body()))
                {
                    var r=group.Body(); r.Version();
                    r.Read(4);
                    int count=r.Read(4);
                    var entities=new List<int>();
                    for (int i=0;i<count;++i) entities.Add(r.Read(4));
                    Require(entities.All(targets.Contains) || !entities.Any(targets.Contains));
                }
        }

        // Never edit a shared property in place. A different image in the same
        // collection may refer to it. Reuse an equivalent angle when available.
        static byte[] Properties(Box iprp,HashSet<int> targets,int turns,List<int[]> together)
        {
            var parts=Boxes(iprp.Body());
            var ipco=One(parts,"ipco"); var ipma=One(parts,"ipma");
            var props=Boxes(ipco.Body());
            var angles=new Dictionary<int,int>();
            for (int i=0;i<props.Count;i++)
                if (props[i].Type=="irot")
                {
                    var angle=props[i].Body();
                    int a=angle.Read(1); Require(a<4 && angle.At==angle.End);
                    angles[i+1]=a;
                }
            var r=ipma.Body();
            int version=r.Read(1),flags=r.Read(3),count=r.Read(4);
            Require(version<=1 && flags<=1 && count<=65535);
            int width=flags+1,mask=width==1?127:32767,essential=mask+1;
            var entries=new MemoryStream();
            var additional=new MemoryStream();
            var done=new HashSet<int>();
            var before=new Dictionary<int,int>();
            for(int i=0;i<count;++i)
            {
                int item=r.Read(2+2*version),n=r.Read(1);
                var refs=new List<int>(n+1);
                for(int j=0;j<n;++j) {
                    int reference=r.Read(width);
                    Require((reference&mask)<=props.Count);
                    refs.Add(reference);
                }
                if (targets.Contains(item))
                {
                    Require(done.Add(item));
                    int old=0,slot=-1;
                    for (int j=0;j<n;++j)
                    {
                        int index=refs[j]&mask;
                        if(index==0) continue;
                        string type=props[index-1].Type;
                        // Mirrors and nonstandard transform ordering require a
                        // different composition. Refuse them instead of guessing.
                        Require(type!="imir" && !(type=="clap" && slot!=-1));
                        if (type=="irot") { Require(slot==-1); slot=j; old=angles[index]; }
                    }
                    before[item]=old;
                    int angle=(old+4-turns)%4; // HEIF counts counterclockwise quarter turns.
                    int use=angles.FirstOrDefault(x=>x.Value==angle).Key;
                    if(use==0)
                    {
                        use=props.Count+1+(int)additional.Length/9;
                        Require(use<=mask);
                        angles.Add(use,angle);
                        Number(additional,4,9); Number(additional,4,0x69726f74); // irot
                        additional.WriteByte((byte)angle);
                    }
                    if(slot==-1) refs.Add(essential|use); else refs[slot]=essential|use;
                }
                Number(entries,2+2*version,item); Number(entries,1,refs.Count);
                foreach (int reference in refs) Number(entries,width,reference);
            }
            Require(r.At==r.End && done.SetEquals(targets));
            // A tone map and its inputs that disagree follow another convention.
            foreach (var set in together) Require(set.All(i=>before[i]==before[set[0]]));
            var output=new MemoryStream();
            output.Write(iprp.Data,iprp.Start,8);
            foreach (var b in parts)
            {
                if(b==ipco)
                {
                    Number(output,4,b.End-b.Start+(int)additional.Length);
                    output.Write(b.Data,b.Start+4,b.End-b.Start-4);
                    additional.WriteTo(output);
                }
                else if(b==ipma)
                {
                    Number(output,4,16+(int)entries.Length);
                    output.Write(b.Data,b.Start+4,12);
                    entries.WriteTo(output);
                }
                else b.Copy(output);
            }
            byte[] data=output.ToArray(); Put(data,0,4,data.Length); return data;
        }

        static void Rebase(Box iloc,List<Box> media,int boundary,int growth)
        {
            var r=iloc.Body(); int version=r.Version(); Require(version<=2);
            int a=r.Read(1),b=r.Read(1);
            int offsetWidth=a>>4,lengthWidth=a&15,baseWidth=b>>4,indexWidth=version==0?0:b&15;
            int count=r.Read(version==2?4:2); Require(count<=65535);
            for(int i=0;i<count;i++)
            {
                r.Read(version==2?4:2);
                int method=version==0?0:r.Read(2);
                Require(method<=1 && r.Read(2)==0);
                int baseAt=r.At,baseValue=r.Read(baseWidth),n=r.Read(2);
                bool before=false,after=false;
                for(int j=0;j<n;j++)
                {
                    r.Read(indexWidth);
                    int at=r.At,offset=r.Read(offsetWidth),length=r.Read(lengthWidth);
                    if (method==1) continue; // relative to idat, which moves as a unit
                    long start=(long)baseValue+offset;
                    Require(media.Any(m=>start>=m.Start+m.Header && start<m.End && start+length<=m.End));
                    if(start<boundary) { before=true; continue; }
                    after=true;
                    if(baseWidth==0) Put(iloc.Data,at,offsetWidth,checked(offset+growth));
                }
                if(baseWidth>0 && after)
                {
                    Require(!before);
                    Put(iloc.Data,baseAt,baseWidth,checked(baseValue+growth));
                }
            }
            Require(r.At==r.End);
        }

        internal static void Write(byte[] source,int turns,Stream target)
        {
            Require(turns>=1 && turns<=3);
            var all=Boxes(new Reader(source,0,source.Length));
            Require(!all.Any(b=>b.Type=="moov" || b.Type=="moof" || b.Type=="sidx"));
            var media=all.Where(b=>b.Type=="mdat").ToList();
            Require(media.Count>0 && media.Count<1024);
            var meta=One(all,"meta"); var r=meta.Body();
            Require(r.Version()==0 && meta.End-meta.Start<=32*1024*1024);
            var children=Boxes(r);
            var pitm=One(children,"pitm").Body();
            int v=pitm.Version(); Require(v<=1);
            var together=new List<int[]>();
            var targets=LinkedItems(children,pitm.Read(v==0?2:4),together);
            Groups(children,targets);
            var iprp=One(children,"iprp");
            var replacement=Properties(iprp,targets,turns,together);
            int growth=replacement.Length-(iprp.End-iprp.Start);
            Rebase(One(children,"iloc"),media,meta.End,growth);
            Put(source,meta.Start,4,meta.End-meta.Start+growth);
            target.Write(source,0,iprp.Start);
            target.Write(replacement,0,replacement.Length);
            target.Write(source,iprp.End,source.Length-iprp.End);
        }
    }
}
