using AutoMapper;
using Microsoft.Extensions.Logging.Abstractions;
using MiniERP.Application.Mapping;

namespace MiniERP.UnitTests;

public class MappingTests
{
    [Fact]
    public void MappingProfile_IsValid() =>
        new MapperConfiguration(c => c.AddProfile<MappingProfile>(), NullLoggerFactory.Instance).AssertConfigurationIsValid();
}
