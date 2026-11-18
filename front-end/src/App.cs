using Mosaik;
using static Mosaik.UI;

namespace Boreal.FrontEnd
{
    internal static class BorealApp
    {
        private static void Main()
        {
            Mosaik.Admin.LazyLoad();
            App.Name = "Boreal Fleet Support";
            App.Initialize(settings =>
            {
                // Home: all cases. Opening one shows CaseRenderer, with its similar cases.
                settings.HomeView = state => SearchArea().WithFacets().OnSearch(s => s.SetBeforeTypesFacet(N.Case.Type));
            }, () => { });
        }
    }
}
