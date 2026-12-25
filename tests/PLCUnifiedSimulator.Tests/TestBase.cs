using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using PLCUnifiedSimulator.Core;
using PLCUnifiedSimulator.Protocols.Mitsubishi;
using PLCUnifiedSimulator.Protocols.Omron;
using PLCUnifiedSimulator.Simulators;
using Xunit;

namespace PLCUnifiedSimulator.Tests;

public class TestBase
{
    public TestBase()
    {
        // Fix console output encoding for test execution.
        // Console を明示的に System.Console と解決する。#32 で PLCUnifiedSimulator.Console
        // アセンブリ（名前空間 PLCUnifiedSimulator.Console）を参照したため、無修飾の Console
        // がその名前空間と解釈されて衝突する。
        System.Console.OutputEncoding = Encoding.UTF8;
    }
}
