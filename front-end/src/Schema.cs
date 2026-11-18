namespace Boreal.FrontEnd
{
    // Node and edge names written by the connector (connector/src/Schema.cs).
    public static class N
    {
        public sealed class Case
        {
            public const string Type = nameof(Case);
            public const string Id = nameof(Id);
            public const string Title = nameof(Title);
            public const string Status = nameof(Status);
            public const string Priority = nameof(Priority);
            public const string Source = nameof(Source);
            public const string IsStub = nameof(IsStub);
            public const string FiledSection = nameof(FiledSection);
            public const string InferredSection = nameof(InferredSection);
            public const string FaultCodes = nameof(FaultCodes);
            public const string Closed = nameof(Closed);
            public const string SimilarityText = nameof(SimilarityText);
        }
        public sealed class Message
        {
            public const string Type = nameof(Message);
            public const string Author = nameof(Author);
            public const string Body = nameof(Body);
        }
        public sealed class Part
        {
            public const string Type = nameof(Part);
            public const string Number = nameof(Number);
            public const string Description = nameof(Description);
        }
        public sealed class Turbine
        {
            public const string Type = nameof(Turbine);
            public const string Serial = nameof(Serial);
        }
        public sealed class Model
        {
            public const string Type = nameof(Model);
            public const string Name = nameof(Name);
        }
        public sealed class FaultCode
        {
            public const string Type = nameof(FaultCode);
        }
        public sealed class Section
        {
            public const string Type = nameof(Section);
        }
        public sealed class Bulletin
        {
            public const string Type = nameof(Bulletin);
            public const string Id = nameof(Id);
            public const string Title = nameof(Title);
        }
    }

    public static class E
    {
        public const string DiagnosedPart = nameof(DiagnosedPart);
        public const string ListedPart = nameof(ListedPart);
        public const string IncidentalPart = nameof(IncidentalPart);
        public const string RefersToBulletin = nameof(RefersToBulletin);
        public const string PrimaryFaultCode = nameof(PrimaryFaultCode);
        public const string InferredSection = nameof(InferredSection);
        public const string ForTurbine = nameof(ForTurbine);
        public const string OfModel = nameof(OfModel);
        public const string HasMessage = nameof(HasMessage);
    }
}
