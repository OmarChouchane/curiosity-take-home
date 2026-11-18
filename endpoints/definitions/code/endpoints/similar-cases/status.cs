[endpoint: Curiosity.Endpoints.Path("similar-cases/status")]
[endpoint: Curiosity.Endpoints.AccessMode("Unrestricted")]
[endpoint: Curiosity.Endpoints.ReadOnly]

// Readiness of the engine: how many cases exist, how many carry text to embed, how many have their vector.
// Poll until "ready" so rankings never run against a half-built embedding index.
var cases = Q().StartAt(N.Case.Type).AsEnumerable().ToList();
var withText = cases.Where(c => (c.GetString(N.Case.SimilarityText) ?? "").Length >= 20).Select(c => c.UID).ToList();
var index = Graph.Internals.Indexes.OfType<SentenceEmbeddingsIndex>(N.Case.Type).FirstOrDefault(i => i.FieldName == N.Case.SimilarityText);
var embedded = index is null ? 0 : withText.Count(index.HasVector);
var queue = index?.GetQueueSize() ?? -1;
return new { cases = cases.Count, withText = withText.Count, embedded, queue, indexFound = index is not null, ready = index is not null && queue == 0 && embedded >= withText.Count };
