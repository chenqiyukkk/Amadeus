using System;
namespace Amadeus.OrbitV3
{
    internal static class Render
    {
        internal static int Compare(string[] args)
        {
            if (args.Length!=1 || (args[0]!="--posters" && args[0]!="--compare")) return 2;
            foreach (CurrentStyle kind in Enum.GetValues(typeof(CurrentStyle)))
                using(var studio=new Studio(kind,14))
                {
                    Console.WriteLine("Rendering "+kind);
                    studio.Save(args[0]=="--compare");
                }
            return 0;
        }
    }
}
