using Curiosity.Library;

namespace Boreal.Connector;

public static class Schema
{
    public static class Nodes
    {
        [Node] public class Case
        {
            [Key] public string Id { get; set; } = "";
            [Property] public string Title { get; set; } = "";
            [Property] public string Status { get; set; } = "";
            [Property] public string Priority { get; set; } = "";
            [Property] public string Source { get; set; } = "";          // S1, S2, Delta, Stub
            [Property] public bool IsStub { get; set; }
            [Property] public string FiledSection { get; set; } = "";
            [Property] public string InferredSection { get; set; } = "";
            [Property] public string FaultCodes { get; set; } = "";
            [Property] public string Closed { get; set; } = "";
            /// <summary>Title + problem and diagnosis sentences, boilerplate removed. The embedding index reads this field.</summary>
            [Property] public string SimilarityText { get; set; } = "";
            [Timestamp] public DateTimeOffset Opened { get; set; }
        }

        [Node] public class Message
        {
            [Key] public string Id { get; set; } = "";
            [Property] public string Author { get; set; } = "";
            [Property] public string Body { get; set; } = "";
            [Timestamp] public DateTimeOffset Sent { get; set; }
        }

        [Node] public class Turbine
        {
            [Key] public string Serial { get; set; } = "";
            [Timestamp] public DateTimeOffset Commissioned { get; set; }
        }

        [Node] public class Model
        {
            [Key] public string Name { get; set; } = "";
            [Property] public string Family { get; set; } = "";
            [Property] public int RatedKw { get; set; }
            [Property] public int RotorM { get; set; }
        }

        [Node] public class Site { [Key] public string Name { get; set; } = ""; [Property] public string Country { get; set; } = ""; }
        [Node] public class Operator { [Key] public string Name { get; set; } = ""; }
        [Node] public class Chapter { [Key] public string Code { get; set; } = ""; [Property] public string Name { get; set; } = ""; }
        [Node] public class Section { [Key] public string Code { get; set; } = ""; [Property] public string Name { get; set; } = ""; }
        [Node] public class Part
        {
            [Key] public string Number { get; set; } = "";
            [Property] public string Description { get; set; } = "";
            [Property] public string Manufacturer { get; set; } = "";
        }
        [Node] public class FaultCode { [Key] public string Code { get; set; } = ""; [Property] public string Description { get; set; } = ""; }
        [Node] public class Bulletin
        {
            [Key] public string Id { get; set; } = "";
            [Property] public string Title { get; set; } = "";
            [Timestamp] public DateTimeOffset Issued { get; set; }
        }
    }

    /// <summary>Every edge is written in both directions so a signal can walk case -> thing -> case.</summary>
    public static class Edges
    {
        // case -> things it shares with other cases (the similarity signals walk these)
        public const string DiagnosedPart = nameof(DiagnosedPart);           public const string DiagnosedIn = nameof(DiagnosedIn);
        public const string ListedPart = nameof(ListedPart);                 public const string ListedIn = nameof(ListedIn);
        public const string IncidentalPart = nameof(IncidentalPart);         public const string IncidentalIn = nameof(IncidentalIn);
        public const string ReportedPart = nameof(ReportedPart);             public const string ReportedIn = nameof(ReportedIn);
        public const string ReplacedPart = nameof(ReplacedPart);             public const string ReplacedIn = nameof(ReplacedIn);
        public const string PrimaryFaultCode = nameof(PrimaryFaultCode);     public const string PrimaryCodeOf = nameof(PrimaryCodeOf);
        public const string HasFaultCode = nameof(HasFaultCode);             public const string FaultCodeOf = nameof(FaultCodeOf);
        public const string RefersToBulletin = nameof(RefersToBulletin);     public const string BulletinOf = nameof(BulletinOf);
        public const string FiledUnder = nameof(FiledUnder);                 public const string FiledCase = nameof(FiledCase);
        public const string InferredSection = nameof(InferredSection);       public const string InferredCase = nameof(InferredCase);
        public const string ForTurbine = nameof(ForTurbine);                 public const string TurbineCase = nameof(TurbineCase);
        public const string HasMessage = nameof(HasMessage);                 public const string MessageOf = nameof(MessageOf);

        // reference structure
        public const string OfModel = nameof(OfModel);                       public const string ModelOf = nameof(ModelOf);
        public const string AtSite = nameof(AtSite);                         public const string SiteOf = nameof(SiteOf);
        public const string OperatedBy = nameof(OperatedBy);                 public const string Operates = nameof(Operates);
        public const string InChapter = nameof(InChapter);                   public const string ChapterOf = nameof(ChapterOf);
        public const string InSection = nameof(InSection);                   public const string SectionOf = nameof(SectionOf);
        public const string AppliesToModel = nameof(AppliesToModel);         public const string ModelHasPart = nameof(ModelHasPart);
        public const string AffectsModel = nameof(AffectsModel);             public const string ModelAffectedBy = nameof(ModelAffectedBy);
        public const string BulletinReplaces = nameof(BulletinReplaces);     public const string ReplacedByBulletin = nameof(ReplacedByBulletin);
        public const string BulletinIntroduces = nameof(BulletinIntroduces); public const string IntroducedByBulletin = nameof(IntroducedByBulletin);
        public const string Supersedes = nameof(Supersedes);                 public const string SupersededBy = nameof(SupersededBy);
    }

    /// <summary>The case edges the connector owns: on an update, any of these that the new state no longer has is removed.</summary>
    public static readonly (string Edge, string Reverse, string TargetType)[] CaseEdges =
    [
        (Edges.DiagnosedPart, Edges.DiagnosedIn, nameof(Nodes.Part)),
        (Edges.ListedPart, Edges.ListedIn, nameof(Nodes.Part)),
        (Edges.IncidentalPart, Edges.IncidentalIn, nameof(Nodes.Part)),
        (Edges.ReportedPart, Edges.ReportedIn, nameof(Nodes.Part)),
        (Edges.ReplacedPart, Edges.ReplacedIn, nameof(Nodes.Part)),
        (Edges.PrimaryFaultCode, Edges.PrimaryCodeOf, nameof(Nodes.FaultCode)),
        (Edges.HasFaultCode, Edges.FaultCodeOf, nameof(Nodes.FaultCode)),
        (Edges.RefersToBulletin, Edges.BulletinOf, nameof(Nodes.Bulletin)),
        (Edges.FiledUnder, Edges.FiledCase, nameof(Nodes.Section)),
        (Edges.InferredSection, Edges.InferredCase, nameof(Nodes.Section)),
        (Edges.ForTurbine, Edges.TurbineCase, nameof(Nodes.Turbine)),
        (Edges.HasMessage, Edges.MessageOf, nameof(Nodes.Message)),
    ];
}
