namespace Performance.Domain;

public sealed record CriterionScore(int Category, int Criterion, decimal Rating, decimal EffectiveWeight, decimal Contribution);
public sealed record CategoryScore(int Category, decimal Rating, decimal Contribution);
public sealed record EvaluationScore(decimal Rating, string Classification, CategoryScore[] Categories, CriterionScore[] Criteria);

public static class EvaluationScoring
{
    public static EvaluationScore? ForSelf(EvaluationTemplateRevision revision, AssessmentRating[] responses)
    {
        var count = revision.Definition().Categories.Sum(x => x.Criteria.Length);
        if (responses.Length != count || responses.Any(x => !x.Rating.HasValue)) return null;
        return Calculate(revision, responses.Select(x => new SupervisorCriterion(x.Category, x.Criterion, x.Rating, false, null, x.Remarks)).ToArray());
    }

    public static EvaluationScore Calculate(EvaluationTemplateRevision revision, SupervisorCriterion[] responses)
    {
        new SupervisorReviewContent(responses, null, null).Validate(revision, false);
        var definition = revision.Definition();
        var provided = responses.ToDictionary(x => (x.Category, x.Criterion));
        var categories = new List<CategoryScore>();
        var criteria = new List<CriterionScore>();
        var sum = 0m;
        for (var c = 0; c < definition.Categories.Length; c++)
        {
            var category = definition.Categories[c];
            var included = new List<(int Index, decimal Weight, decimal Rating)>();
            for (var i = 0; i < category.Criteria.Length; i++)
            {
                if (!provided.TryGetValue((c, i), out var response))
                    throw new ArgumentException($"Rate {category.Criteria[i].Name} or provide an authorized exclusion.");
                if (response.NotApplicable) continue;
                var rating = response.Rating ?? throw new ArgumentException($"Rate {category.Criteria[i].Name}.");
                included.Add((i, category.Criteria[i].Weight, rating));
            }
            var includedWeight = included.Sum(x => x.Weight);
            if (includedWeight == 0) throw new ArgumentException($"At least one criterion in {category.Name} must be rated.");
            var categoryRating = 0m;
            foreach (var value in included)
            {
                var share = value.Weight / includedWeight;
                var weight = category.Weight * share;
                categoryRating += value.Rating * share;
                criteria.Add(new(c, value.Index, value.Rating, Round(weight), Round(value.Rating * weight / 100m)));
            }
            var contribution = categoryRating * category.Weight / 100m;
            categories.Add(new(c, Round(categoryRating), Round(contribution)));
            sum += contribution;
        }
        var rounded = Round(sum);
        return new(rounded, Classify(revision.Ratings(), rounded), categories.ToArray(), criteria.ToArray());
    }

    public static string Classify(RatingDefinition definition, decimal rating) =>
        definition.Thresholds.Where(x => x.Minimum <= rating).OrderByDescending(x => x.Minimum).First().Label;

    private static decimal Round(decimal number) => decimal.Round(number, 2, MidpointRounding.AwayFromZero);
}
