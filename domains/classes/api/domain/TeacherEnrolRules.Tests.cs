using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class TeacherEnrolRulesTests
{
    [TestCase(3, true)]
    [TestCase(4, true)]
    [TestCase(5, true)]
    [TestCase(1, false)]
    [TestCase(2, false)]
    [TestCase(6, false)]
    [TestCase(0, false)]
    [TestCase(-1, false)]
    public void Only_Miqdad_Ammar_and_Bilal_are_open_levels(int levelId, bool open) =>
        Assert.That(TeacherEnrolRules.IsOpenLevel(levelId), Is.EqualTo(open));

    [Test]
    public void A_class_with_no_level_is_closed() =>
        Assert.That(TeacherEnrolRules.IsOpenLevel(null), Is.False);

    [TestCase(true, false, 1, true)]
    [TestCase(true, true, 1, true)]
    [TestCase(false, true, 3, true)]
    [TestCase(false, true, 4, true)]
    [TestCase(false, true, 5, true)]
    [TestCase(false, true, 1, false)]
    [TestCase(false, true, 2, false)]
    [TestCase(false, true, 99, false)]
    [TestCase(false, false, 3, false)]
    public void May_change_students_when_enrol_is_held_or_the_teacher_holds_the_taught_right_on_an_open_level(bool enrol, bool taught, int levelId, bool expected) =>
        Assert.That(TeacherEnrolRules.MayChange(enrol, taught, levelId), Is.EqualTo(expected));
}
