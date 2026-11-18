using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mosaik;
using Mosaik.Components;
using Mosaik.GraphDB.Similarity;
using Mosaik.Schema;
using Tesserae;
using UID;
using static Tesserae.UI;
using static Mosaik.UI;
using Node = Mosaik.Schema.Node;

namespace Boreal.FrontEnd
{
    /// <summary>
    /// The case page. The library's NodeRendererBase draws the properties, the related parts, turbine, bulletin and
    /// the conversation (messages are related nodes). This class adds one tab: the similar cases.
    /// </summary>
    public class CaseRenderer : NodeRendererBase
    {
        public CaseRenderer() : base(new SchemaStyleInfo
        {
            Name = N.Case.Type,
            DisplayName = "Case",
            LabelField = N.Case.Title,
            Color = "#1f6f8b",
            Icon = UIcons.CommentsQuestion.ToString(),
        }) { }

        protected override IEnumerable<NodeTab> BuildTabs(Node node, IReadOnlyList<RelationshipGroup> groups, NodeView view)
        {
            IComponent similar = null;   // built once: the tab asks for its content on every show
            yield return new NodeTab
            {
                Id = "similar-cases",
                Label = "Similar cases",
                TabTitle = () => TextBlock("Similar cases"),
                TabContent = () => similar ?? (similar = SimilarCases(node)),
            };
            foreach (var tab in base.BuildTabs(node, groups, view)) yield return tab;
        }

        // The embedding text is long and only there for the engine.
        protected override IEnumerable<string> GetDisplayPropertyNames(Node node) =>
            base.GetDisplayPropertyNames(node).Where(p => p != N.Case.SimilarityText);

        /// <summary>
        /// A SearchArea in Similarity Engine mode: the similar-cases endpoint ranks, the search box filters and adds its
        /// text as one more signal, the facets filter. The evidence callback shows, per result, what it shares with
        /// this case (diagnosed part, fault code, bulletin, section).
        /// </summary>
        private static IComponent SimilarCases(Node node)
        {
            var id = node.GetString(N.Case.Id);
            var seedEvidence = LoadEvidenceAsync(node.UID);
            // The search area asks again for paging, sorting and facets; the ranking only changes with the query text.
            var results = new Dictionary<string, Task<SimilarityResult>>();
            Task<SimilarityResult> Rank(SearchRequest request)
            {
                var query = QueryText(request) ?? "";
                if (!results.TryGetValue(query, out var task))
                    results[query] = task = Mosaik.API.Endpoints.CallAsync<SimilarityResult>("similar-cases",
                        new { CaseId = id, Query = query.Length == 0 ? null : query }, readOnlyCompatible: true);
                return task;
            }
            var area = SearchArea()
                .WithFacets()
                .WithSimilarityEngine(
                    Rank,
                    async (candidate, result) => SharedWith(await seedEvidence, await LoadEvidenceAsync(candidate)));
            area.SearchFor(new SearchRequest("*").WithExcludeUIDs(new[] { node.UID }));
            return area;
        }

        // Evidence per engine signal: the keys are the signal names in the engine's result, so the library can list the
        // shared items under that signal's part of the contribution bar.
        private static readonly (string Signal, string Type, string Edge)[] EvidenceEdges =
        {
            ("DiagnosedPart", N.Part.Type, E.DiagnosedPart),
            ("MentionedPart", N.Part.Type, E.ListedPart),
            ("PrimaryFaultCode", N.FaultCode.Type, E.PrimaryFaultCode),
            ("Bulletin", N.Bulletin.Type, E.RefersToBulletin),
            ("InferredSection", N.Section.Type, E.InferredSection),
        };

        private static async Task<Dictionary<string, HashSet<UID128>>> LoadEvidenceAsync(UID128 caseUID)
        {
            var evidence = new Dictionary<string, HashSet<UID128>>();
            foreach (var (signal, type, edge) in EvidenceEdges)
            {
                var found = await Mosaik.API.Query.StartAt(caseUID).Out(type, edge).GetUIDsAsync();
                if (!evidence.TryGetValue(signal, out var set)) evidence[signal] = set = new HashSet<UID128>();
                set.UnionWith(found.UIDs);
            }
            // MentionedPart covers diagnosed and listed parts, like the engine signal.
            evidence["MentionedPart"].UnionWith(evidence["DiagnosedPart"]);
            return evidence;
        }

        private static Dictionary<string, UID128[]> SharedWith(Dictionary<string, HashSet<UID128>> seed, Dictionary<string, HashSet<UID128>> candidate) =>
            seed.Select(kv => (kv.Key, Shared: kv.Value.Where(candidate[kv.Key].Contains).ToArray()))
                .Where(x => x.Shared.Length > 0)
                .ToDictionary(x => x.Key, x => x.Shared);

        // The search box text, or null for the initial "*" search.
        private static string QueryText(SearchRequest request)
        {
            var text = request?.Query?.Value;
            return string.IsNullOrWhiteSpace(text) || text.Trim() == "*" ? null : text.Trim();
        }
    }
}
