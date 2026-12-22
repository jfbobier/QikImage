using System;
using System.Globalization;
using System.IO;
using System.Resources;
using System.Threading;
using System.Windows.Forms;

namespace Photos
{
    internal static class Locale
    {
        internal static readonly string[] Codes = {"en","fr","es","pt","zh-Hans"};
        internal static readonly string[] Names = {"English","Français","Español","Português","简体中文"};
        static readonly ResourceManager Table = new ResourceManager("Photos.Strings",typeof(Locale).Assembly);
        static string Config => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                             "QikImage","language.txt");
        public static string T(string key) => Table.GetString(key) ?? key;
        public static void Start()
        {
            string code = "en";
            try { if (File.Exists(Config)) code=File.ReadAllText(Config).Trim(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Set(code,false);
        }
        public static void Set(string code, bool write)
        {
            if (Array.IndexOf(Codes,code)<0) code="en";
            if (write) { Directory.CreateDirectory(Path.GetDirectoryName(Config)); File.WriteAllText(Config,code); }
            CultureInfo.DefaultThreadCurrentUICulture = Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        }
    }

    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool test=args.Length==1 && args[0]=="--self-test";
            using (var initial=args.Length==0 || test ? null : new FirstOpen(args[0]))
                return Run(initial,test);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int Run(FirstOpen initial,bool test)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Locale.Start();
            if (test)
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                return Tests.Run();
            }
            Application.Run(new Viewer(initial));
            return 0;
        }
    }
}
