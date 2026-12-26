using MovingDay.Moving;

namespace MovingDay.Tests.Moving;

public class PersonNameTests
{
    [Fact]
    public void The_long_and_the_short_way_to_write_a_name_are_the_same_person()
    {
        var full = PersonName.Of("CN=Rosa Lindqvist/OU=Harbour/O=PortOtter");

        Assert.Equal(full, PersonName.Of("Rosa Lindqvist/Harbour/PortOtter"));
        Assert.Equal(full, PersonName.Of("cn=rosa lindqvist/ou=harbour/o=portotter"));
        Assert.Equal("Rosa Lindqvist", full.Shown);
    }

    [Fact]
    public void Two_people_with_the_same_name_in_two_offices_stay_two_people()
    {
        Assert.NotEqual(PersonName.Of("CN=Tan Wei Ming/OU=Harbour/O=PortOtter"), PersonName.Of("CN=Tan Wei Ming/OU=Customs/O=PortOtter"));
    }

    [Fact]
    public void A_name_without_an_office_is_a_name_too()
    {
        Assert.Equal("Old Ibrahim", PersonName.Of("Old Ibrahim").Shown);
        Assert.False(PersonName.Of("Old Ibrahim").IsRole);
    }

    [Fact]
    public void A_role_is_not_a_person()
    {
        // In Notes a name in square brackets is a role: everybody who has it may read the document.
        Assert.True(PersonName.Of("[Safety]").IsRole);
        Assert.Equal("[Safety]", PersonName.Of("[Safety]").Full);
    }
}
