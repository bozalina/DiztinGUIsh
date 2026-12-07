using System;
using System.IO;
using Diz.Core.export;
using Diz.Core.Interfaces;
using Diz.Core.model;
using Diz.Core.model.snes;
using Diz.Cpu._65816;
using Diz.LogWriter;
using Diz.LogWriter.util;
using FluentAssertions;
using Xunit;

namespace Diz.Test.Tests.LogCreatorTests;

/// <summary>
/// A JSL whose operand names a ROM byte through a mirror bank ($01:8010 for HiROM's $C1:8010) must not mint a
/// placeholder at the mirror address when a project label already names that byte at its canonical address:
/// the placeholder is an equate nothing uses, and it reads as an unnamed routine.
/// </summary>
public class MirrorTargetTempLabelTests
{
    private const int TargetPc = 0x18010;              // HiROM: $C1:8010, mirrored at $01:8010
    private const int CanonicalTarget = 0xC18010;
    private const string AuthoredName = "target_routine";

    private static Data BuildFixture(bool labelTheCanonicalTarget)
    {
        var data = new Data { RomMapMode = RomMapMode.HiRom, RomSpeed = RomSpeed.FastRom };
        var romBytes = new RomBytes();
        for (var i = 0; i < TargetPc + 0x10; i++)
            romBytes.Add(new RomByte { Rom = 0, TypeFlag = FlagType.Data8Bit });
        data.RomBytes = romBytes;

        // JSL $018010 at PC 0, then RTL at the target.
        byte[] jsl = [0x22, 0x10, 0x80, 0x01];
        for (var i = 0; i < jsl.Length; i++)
        {
            data.RomBytes[i].Rom = jsl[i];
            data.RomBytes[i].TypeFlag = i == 0 ? FlagType.Opcode : FlagType.Operand;
        }
        data.RomBytes[TargetPc].Rom = 0x6B;
        data.RomBytes[TargetPc].TypeFlag = FlagType.Opcode;

        data.Apis.AddIfDoesntExist(new SnesApi(data));
        if (labelTheCanonicalTarget)
            data.Labels.AddLabel(CanonicalTarget, new Label { Name = AuthoredName });
        return data;
    }

    private static string ExportLabelsAsm(Data data)
    {
        var outDir = Path.Combine(Path.GetTempPath(), "diz-test-mirrortarget-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outDir);
        try
        {
            var logCreator = new LogCreator
            {
                Data = new LogCreatorByteSource(data),
                Settings = new LogWriterSettings
                {
                    Structure = LogWriterSettings.FormatStructure.OneBankPerFile,
                    OutputToString = false,
                    FileOrFolderOutPath = outDir,
                },
            };
            var result = logCreator.CreateLog();
            result.Success.Should().BeTrue("msg: {0}", result.FatalErrorMsg ?? "(none)");
            var path = Path.Combine(outDir, "labels.asm");
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }
        finally
        {
            try { Directory.Delete(outDir, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public void MirrorTargetOfALabeledByteMintsNoPlaceholder()
    {
        ExportLabelsAsm(BuildFixture(labelTheCanonicalTarget: true)).Should().NotContain("CODE_FL_018010");
    }

    [Fact]
    public void MirrorTargetOfAnUnlabeledByteStillGetsOne()
    {
        ExportLabelsAsm(BuildFixture(labelTheCanonicalTarget: false)).Should().Contain("CODE_FL_018010");
    }
}
