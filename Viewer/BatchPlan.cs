using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using static Photos.Locale;

namespace Photos
{
    // One naming function drives the preview, the dry run and actual writes.
    internal sealed class BatchPlan
    {
        internal readonly List<string> Sources, Targets=new List<string>();
        internal readonly long Next;
        internal const long Limit=999999999;
        static readonly Regex tokens=new Regex(@"#+|\$N|\{name\}|\{n\}",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static string Filename(string source,long counter,string template,string extension)
        {
            string original=Path.GetFileNameWithoutExtension(source);
            string stem=tokens.Replace(template,m=>
            {
                if (m.Value[0]=='#' || m.Value.Equals("{n}",StringComparison.OrdinalIgnoreCase))
                {
                    int width=m.Value[0]=='#' ? m.Length : 4;
                    if (width>32 || counter<0 || counter>Limit) throw new ArgumentException(T("BadName"));
                    return counter.ToString(CultureInfo.InvariantCulture).PadLeft(width,'0');
                }
                return original;
            });
            string name=stem+(extension??Path.GetExtension(source));
            if (string.IsNullOrWhiteSpace(stem) || name.Length>255 ||
                stem.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || stem.EndsWith(".") || stem.EndsWith(" ") ||
                Regex.IsMatch(stem,@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",RegexOptions.IgnoreCase))
                throw new ArgumentException(T("BadName"));
            return name;
        }

        internal BatchPlan(List<string> files,string dest,string pattern,string ext,long start,long increment,
                           bool inPlace,CancellationToken token)
        {
            if (files.Count==0) throw new IOException(T("Empty"));
            if (inPlace && ext!=null) throw new ArgumentException(T("Conflict"));
            Sources=files;
            var unique=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long n=start;
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                string parent=inPlace ? Path.GetDirectoryName(file) : dest;
                string path=Path.GetFullPath(Path.Combine(parent,Filename(file,n,pattern,ext)));
                bool same=inPlace && string.Equals(file,path,StringComparison.OrdinalIgnoreCase);
                if (!File.Exists(file)) throw new FileNotFoundException(file);
                if (!unique.Add(path) || (!same && (File.Exists(path) || Directory.Exists(path))))
                    throw new IOException(T("Conflict")+"\n"+path);
                Targets.Add(same ? file : path);
                n=checked(n+increment);
            }
            Next=n;
        }
        internal void Rename(CancellationToken token,IProgress<int> progress)
        {
            // The preflight rejects occupied destinations, including swaps. File.Move
            // also refuses a destination created between preflight and commit.
            int done=0;
            try
            {
                int last=0;
                while (done<Sources.Count)
                {
                    token.ThrowIfCancellationRequested();
                    if (Sources[done]!=Targets[done]) File.Move(Sources[done],Targets[done]);
                    done++;
                    int percent=done*100/Sources.Count;
                    if (percent>last) { last=percent; progress?.Report(last); }
                }
            }
            catch (Exception failure)
            {
                var pending=new List<string>();
                for (int i=done-1;i>=0;i--)
                {
                    if (Sources[i]==Targets[i]) continue;
                    try { File.Move(Targets[i],Sources[i]); }
                    catch (Exception ex) { pending.Add(Targets[i]+" → "+Sources[i]+"  "+ex.Message); }
                }
                if (pending.Count>0) throw new IOException(T("Rollback")+"\n"+string.Join("\n",pending),failure);
                throw;
            }
        }
    }
}
