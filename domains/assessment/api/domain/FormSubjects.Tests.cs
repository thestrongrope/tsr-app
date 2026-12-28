using NUnit.Framework;

namespace Tsr.Assessment.Api.Domain;

public sealed class FormSubjectsTests
{
    [TestCase("Aqaed", "aqaed")]
    [TestCase("અકાએદ", "aqaed")]
    [TestCase("Ahkam", "ahkam")]
    [TestCase("એહકામ", "ahkam")]
    [TestCase("અરબી", "arabic")]
    [TestCase("Quran", "quran")]
    [TestCase("કુરઆન", "quran")]
    [TestCase("ફારસી", "other")]
    [TestCase("ઉર્દુ", "other")]
    [TestCase(" quran ", "quran")]
    [TestCase("Geography", null)]
    [TestCase("", null)]
    public void TC_MCQFORM_R7_02_a_topic_has_its_subject_of_the_class_form_and_an_unknown_one_none(string topic, string? expected) =>
        Assert.That(FormSubjects.Of(topic), Is.EqualTo(expected));
}
