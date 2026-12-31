using NUnit.Framework;
using Tsr.Access.Api;

namespace Tsr.Content.Api.Domain;

/// <summary>The video guide list (VID-R1, VID-R4, VID-R7): the released file is read, and a faulty one is refused naming the entry.</summary>
public sealed class VideoGuidesTests
{
    private const string Good = """{"title":"A","description":"About A","url":"https://media.example.invalid/a.mp4","audiences":["members"]}""";

    private static readonly string[] ThreeGroups = ["teachers", "class-admins", "cc-admins"];
    private static readonly string[] CcAdminsOnly = ["cc-admins"];
    private static readonly string[] Titles = ["How to fill class forms", "How to conduct MCQs", "Class admin tour", "CC admin tour"];

    [Test]
    public void The_released_list_has_each_video_for_its_groups()
    {
        var guides = VideoGuideList.Released().Guides;

        Assert.That(guides.Select(g => g.Title), Is.EqualTo(Titles));
        Assert.Multiple(() =>
        {
            foreach (var guide in guides)
            {
                Assert.That(guide.Description, Is.Not.Empty);
                Assert.That(guide.Url, Does.StartWith("https://content.thestrongrope.com/video-guides/"));
                Assert.That(guide.Audiences, Is.EquivalentTo(guide.Title == "CC admin tour" ? CcAdminsOnly : ThreeGroups));
            }
        });
    }

    [TestCase("""{"title":"B","description":"d","url":"https://media.example.invalid/b.mp4"}""", "no audience", TestName = "An entry without audiences is refused")]
    [TestCase("""{"title":"B","description":"d","url":"https://media.example.invalid/b.mp4","audiences":[]}""", "no audience", TestName = "An entry with no audience is refused")]
    [TestCase("""{"title":"B","description":"d","url":"https://media.example.invalid/b.mp4","audiences":["teacher"]}""", "unknown audience 'teacher'", TestName = "An unknown audience is refused")]
    [TestCase("""{"description":"d","url":"https://media.example.invalid/b.mp4","audiences":["members"]}""", "no title", TestName = "A missing title is refused")]
    [TestCase("""{"title":"B","url":"https://media.example.invalid/b.mp4","audiences":["members"]}""", "no description", TestName = "A missing description is refused")]
    [TestCase("""{"title":"B","description":"d","url":"http://media.example.invalid/b.mp4","audiences":["members"]}""", "not an https address", TestName = "An http address is refused")]
    [TestCase("""{"title":"B","description":"d","url":"https://media.example.invalid/a.mp4","audiences":["members"]}""", "repeated address", TestName = "A repeated address is refused")]
    [TestCase("null", "empty entry", TestName = "A null entry is refused")]
    public void A_faulty_entry_is_refused_and_named(string entry, string fault)
    {
        var error = Assert.Throws<InvalidDataException>(() => VideoGuideList.Parse($"[{Good},{entry}]"));

        Assert.That(error!.Message, Does.Contain("entry 2").And.Contain(fault));
    }

    [Test]
    public void A_caller_with_token_0_gets_nothing_even_as_a_super_admin()
    {
        var list = VideoGuideList.Parse($"[{Good}]");
        var scopes = UserAccess.None.Scopes;

        Assert.That(list.For(0, 1, scopes), Is.Empty);
        Assert.That(list.For(900001, 0, scopes), Has.Count.EqualTo(1));
    }
}
