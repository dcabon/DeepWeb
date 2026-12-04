using DeepWeb.Core.Entities;

namespace DeepWeb.Infrastructure.Data;

/// <summary>
/// Minimalne dane startowe frameworka. Treść (kategorie, tagi, artykuły) i tożsamość serwisu
/// (nazwa, logo, SEO) ustawia administrator — tożsamość w kreatorze /setup.
/// </summary>
public static class DataSeeder
{
    public static void Seed(AppDbContext context)
    {
        EnsureSiteSettings(context);
        EnsureDefaultCategory(context);
        EnsureBuiltInThemes(context);
    }

    public const string ExampleArticleSlug = "example-article";

    /// <summary>
    /// Wywoływane raz, po zakończeniu kreatora /setup: dodaje przykładowy artykuł (zdjęcie, źródło, tagi,
    /// sekcje ze spisem treści, wyróżnienie, formatowanie HTML) i przykładowy quiz. Każdy z nich pomija,
    /// jeśli w bazie są już artykuły lub quizy.
    /// </summary>
    public static void SeedExampleContent(AppDbContext context)
    {
        SeedExampleArticle(context);
        SeedExampleQuiz(context);
    }

    public const string ExampleQuizSlug = "example-quiz";

    // Quiz pokazuje: opis, zdjęcie, wyróżnienie na stronie głównej, pytania z obrazem i bez, 2–4 odpowiedzi.
    private static void SeedExampleQuiz(AppDbContext context)
    {
        if (context.Quizzes.Any())
        {
            return;
        }

        var questions = new (string Text, string? ImageUrl, string[] Answers, int Correct)[]
        {
            ("Ile planet liczy Układ Słoneczny?", "/images/example-article.svg", ["7", "8", "9", "10"], 1),
            ("Która planeta jest największa?", null, ["Ziemia", "Saturn", "Jowisz", "Neptun"], 2),
            ("Słońce jest gwiazdą.", null, ["Prawda", "Fałsz"], 0),
            ("Ile mniej więcej trwa podróż światła ze Słońca do Ziemi?", null, ["8 sekund", "8 minut", "8 godzin"], 1),
            ("Jak nazywa się naturalny satelita Ziemi?", null, ["Fobos", "Europa", "Tytan", "Księżyc"], 3)
        };

        var quiz = new Quiz
        {
            Title = "Example quiz",
            Slug = ExampleQuizSlug,
            Description = "Przykładowy quiz z pięcioma pytaniami: z obrazem i bez, z różną liczbą odpowiedzi. Edytuj go lub usuń w panelu administratora.",
            ImageUrl = "/images/example-article.svg",
            CreatedAt = DateTime.UtcNow,
            IsPublished = true,
            IsActive = true,
            IsFeatured = true
        };

        for (var i = 0; i < questions.Length; i++)
        {
            var question = new QuizQuestion
            {
                QuestionText = questions[i].Text,
                ImageUrl = questions[i].ImageUrl,
                OrderIndex = i
            };

            for (var j = 0; j < questions[i].Answers.Length; j++)
            {
                question.Answers.Add(new QuizAnswer
                {
                    AnswerText = questions[i].Answers[j],
                    IsCorrect = j == questions[i].Correct,
                    OrderIndex = j
                });
            }

            quiz.Questions.Add(question);
        }

        context.Quizzes.Add(quiz);
        context.SaveChanges();
    }

    private static void SeedExampleArticle(AppDbContext context)
    {
        if (context.Articles.Any())
        {
            return;
        }

        EnsureDefaultCategory(context);
        var category = context.Categories.OrderBy(c => c.Id).First();

        var tags = new[] { ("Przykład", "przyklad"), ("Poradnik", "poradnik"), ("DeepWeb", "deepweb") }
            .Select(t => context.Tags.FirstOrDefault(x => x.Slug == t.Item2) ?? new Tag { Name = t.Item1, Slug = t.Item2 })
            .ToList();

        var now = DateTime.UtcNow;
        var article = new Article
        {
            Title = "Example article",
            Slug = ExampleArticleSlug,
            Summary = "Przykładowy artykuł pokazujący wszystkie możliwości DeepWeb: zdjęcie, źródło, tagi, sekcje ze spisem treści i bogate formatowanie. Edytuj go lub usuń w panelu administratora.",
            Content = "<p>Ten artykuł został utworzony automatycznie po zakończeniu konfiguracji serwisu. Jego treść jest podzielona na sekcje — znajdziesz je poniżej.</p>",
            ImageUrl = "/images/example-article.svg",
            SourceName = "DeepWeb",
            SourceUrl = "https://github.com/dcabon/DeepWeb",
            PublishedAt = now,
            CreatedAt = now,
            IsPublished = true,
            IsActive = true,
            IsFeaturedInGrid = true,
            Category = category
        };

        foreach (var tag in tags)
        {
            article.ArticleTags.Add(new ArticleTag { Article = article, Tag = tag });
        }

        var sections = new (string Title, string Slug, string Html)[]
        {
            ("Wprowadzenie", "wprowadzenie", """
                <p>Lorem ipsum dolor sit amet, <strong>consectetur adipiscing elit</strong>. Sed do eiusmod tempor
                incididunt ut labore et <em>dolore magna aliqua</em>. Ut enim ad minim veniam, quis nostrud
                exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat.</p>
                <p>Duis aute irure dolor in <a href="https://pl.wikipedia.org/wiki/Lorem_ipsum" target="_blank" rel="noopener">reprehenderit in voluptate</a>
                velit esse cillum dolore eu fugiat nulla pariatur. Excepteur sint occaecat cupidatat non proident,
                sunt in culpa qui officia deserunt mollit anim id est laborum.</p>
                <blockquote>
                  <p>„Dobry artykuł zaczyna się od jednego zdania, które chce się przeczytać do końca.”</p>
                </blockquote>
                """),
            ("Formatowanie treści", "formatowanie-tresci", """
                <h3>Listy</h3>
                <p>Treść może zawierać listy punktowane:</p>
                <ul>
                  <li>Curabitur pretium tincidunt lacus.</li>
                  <li>Nulla gravida orci a odio, et tempus feugiat.</li>
                  <li>Integer in mauris eu nibh euismod gravida.</li>
                </ul>
                <p>…oraz numerowane:</p>
                <ol>
                  <li>Otwórz panel administratora.</li>
                  <li>Wybierz <em>Artykuły</em> i kliknij <strong>Edytuj</strong>.</li>
                  <li>Dodaj, zmień lub usuń sekcje.</li>
                </ol>
                <h3>Tabela</h3>
                <table>
                  <thead><tr><th>Element</th><th>Gdzie się pojawia</th></tr></thead>
                  <tbody>
                    <tr><td>Zdjęcie główne</td><td>Nagłówek artykułu, kafelki, Open Graph</td></tr>
                    <tr><td>Tagi</td><td>Pod treścią i na stronach /tag</td></tr>
                    <tr><td>Sekcje</td><td>Spis treści po lewej stronie</td></tr>
                  </tbody>
                </table>
                <h3>Kod</h3>
                <p>Fragmenty kodu, np. <code>dotnet run</code>, można też wstawiać jako blok:</p>
                <pre><code>public string Greet(string name) =&gt; $"Witaj, {name}!";</code></pre>
                """),
            ("Obrazy i multimedia", "obrazy-i-multimedia", """
                <p>Praesent dapibus, neque id cursus faucibus, tortor neque egestas augue, eu vulputate magna eros eu
                erat. Aliquam erat volutpat. Nam dui mi, tincidunt quis, accumsan porttitor, facilisis luctus, metus.</p>
                <figure>
                  <img src="/images/example-article.svg" alt="Ilustracja przykładowego artykułu" loading="lazy" />
                  <figcaption>Obraz wstawiony w treść sekcji, z podpisem.</figcaption>
                </figure>
                <hr />
                <p>Phasellus ultrices nulla quis nibh. Quisque a lectus. Donec consectetuer ligula vulputate sem tristique
                cursus. Nam nulla quam, gravida non, commodo a, sodales sit amet, nisi.</p>
                """),
            ("Podsumowanie", "podsumowanie", """
                <p>To wszystko, czego potrzebujesz, aby zacząć. Ten artykuł jest <strong>wyróżniony</strong> na stronie
                głównej, ma kategorię, trzy tagi i źródło. Gdy dodasz własne treści, możesz go
                <em>wyłączyć</em> albo całkiem usunąć w panelu administratora.</p>
                """)
        };

        for (var i = 0; i < sections.Length; i++)
        {
            article.Sections.Add(new ArticleSection
            {
                Title = sections[i].Title,
                Slug = sections[i].Slug,
                Content = sections[i].Html.Trim(),
                OrderIndex = i
            });
        }

        context.Articles.Add(article);
        context.SaveChanges();
    }

    private static readonly Theme[] BuiltInThemes =
    [
        new()
        {
            Key = "classic", Name = "Klasyczny", Description = "Bordowy akcent, jasne tło — wygląd bazowy.",
            LightVariablesJson = """{"--accent":"#8b2c2a","--accent-hover":"#a33633"}""",
            DarkVariablesJson = """{"--accent":"#b03a36","--accent-hover":"#c84642"}"""
        },
        new()
        {
            Key = "ocean", Name = "Ocean", Description = "Chłodny niebieski akcent.",
            LightVariablesJson = """{"--accent":"#1d4ed8","--accent-hover":"#2563eb","--border-dark":"#0f1e3d"}""",
            DarkVariablesJson = """{"--accent":"#3b82f6","--accent-hover":"#60a5fa","--bg-primary":"#050a14","--bg-secondary":"#0b1322"}"""
        },
        new()
        {
            Key = "forest", Name = "Las", Description = "Zielony akcent, ciepłe szarości.",
            LightVariablesJson = """{"--accent":"#2f6b3a","--accent-hover":"#3a8247","--bg-secondary":"#f4f6f1","--border-dark":"#14241a"}""",
            DarkVariablesJson = """{"--accent":"#4caf62","--accent-hover":"#66c27a","--bg-primary":"#060906","--bg-secondary":"#0d130e"}"""
        }
    ];

    private static void EnsureBuiltInThemes(AppDbContext context)
    {
        var existingKeys = context.Themes.Select(t => t.Key).ToHashSet();
        var missing = BuiltInThemes.Where(t => !existingKeys.Contains(t.Key)).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        context.Themes.AddRange(missing.Select(t => new Theme
        {
            Key = t.Key,
            Name = t.Name,
            Description = t.Description,
            Author = "DeepWeb",
            LightVariablesJson = t.LightVariablesJson,
            DarkVariablesJson = t.DarkVariablesJson,
            Source = ThemeSource.BuiltIn
        }));
        context.SaveChanges();
    }

    private static void EnsureSiteSettings(AppDbContext context)
    {
        if (context.SiteSettings.Any())
        {
            return;
        }

        context.SiteSettings.Add(new SiteSettings());
        context.SaveChanges();
    }

    // Artykuł wymaga kategorii, więc świeża instalacja dostaje jedną, którą można potem przemianować.
    private static void EnsureDefaultCategory(AppDbContext context)
    {
        if (context.Categories.Any())
        {
            return;
        }

        context.Categories.Add(new Category { Name = "Ogólne", Slug = "ogolne", Description = "Kategoria domyślna" });
        context.SaveChanges();
    }
}
