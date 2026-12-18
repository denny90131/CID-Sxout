using System.IO;
using System.Linq;
using CidSxout.Models;
using Xunit;

namespace CidSxout.Tests;

public class SclDocumentTests
{
    private static SclDocument Load(string scl)
    {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cid");
        File.WriteAllText(path, scl);
        try { return SclDocument.Load(path); }
        finally { File.Delete(path); }
    }

    private const string Templates = """
        <DataTypeTemplates>
          <LNodeType id="LLN0Type" lnClass="LLN0">
            <DO name="Mod" type="ENCType"/>
          </LNodeType>
          <LNodeType id="XCBRType" lnClass="XCBR">
            <DO name="Pos" type="DPCType"/>
            <DO name="BlkOpn" type="SPCType"/>
          </LNodeType>
          <LNodeType id="ATCCType" lnClass="ATCC">
            <DO name="TapChg" type="APCType"/>
          </LNodeType>
          <DOType id="ENCType" cdc="ENC">
            <DA name="stVal" fc="ST" bType="Enum" type="ModEnum"/>
          </DOType>
          <DOType id="DPCType" cdc="DPC">
            <DA name="stVal" fc="ST" bType="Dbpos"/>
            <DA name="q" fc="ST" bType="Quality"/>
            <DA name="t" fc="ST" bType="Timestamp"/>
            <DA name="Oper" fc="CO" bType="Struct" type="OperType"/>
            <DA name="SBOw" fc="CO" bType="Struct" type="OperType"/>
            <DA name="Cancel" fc="CO" bType="Struct" type="CancelType"/>
            <DA name="ctlModel" fc="CF" bType="Enum" type="CtlModelEnum"><Val>4</Val></DA>
          </DOType>
          <DOType id="SPCType" cdc="SPC">
            <DA name="stVal" fc="ST" bType="BOOLEAN"/>
            <DA name="Oper" fc="CO" bType="Struct" type="OperType"/>
            <DA name="ctlModel" fc="CF" bType="Enum" type="CtlModelEnum"><Val>1</Val></DA>
          </DOType>
          <DOType id="APCType" cdc="APC">
            <DA name="mxVal" fc="MX" bType="Struct" type="AnalogueType"/>
            <DA name="Oper" fc="CO" bType="Struct" type="OperType"/>
            <DA name="ctlModel" fc="CF" bType="Enum" type="CtlModelEnum"><Val>3</Val></DA>
          </DOType>
          <DAType id="OperType">
            <BDA name="ctlVal" bType="BOOLEAN"/>
            <BDA name="origin" bType="Struct" type="OriginType"/>
            <BDA name="ctlNum" bType="INT8U"/>
            <BDA name="T" bType="Timestamp"/>
            <BDA name="Test" bType="BOOLEAN"/>
            <BDA name="Check" bType="Check"/>
          </DAType>
          <DAType id="CancelType">
            <BDA name="ctlVal" bType="BOOLEAN"/>
          </DAType>
          <DAType id="OriginType">
            <BDA name="orCat" bType="Enum" type="OrCatEnum"/>
            <BDA name="orIdent" bType="Octet64"/>
          </DAType>
          <DAType id="AnalogueType">
            <BDA name="f" bType="FLOAT32"/>
          </DAType>
          <EnumType id="ModEnum">
            <EnumVal ord="1">on</EnumVal>
            <EnumVal ord="2">blocked</EnumVal>
          </EnumType>
          <EnumType id="CtlModelEnum">
            <EnumVal ord="0">status-only</EnumVal>
            <EnumVal ord="1">direct-with-normal-security</EnumVal>
            <EnumVal ord="2">sbo-with-normal-security</EnumVal>
            <EnumVal ord="3">direct-with-enhanced-security</EnumVal>
            <EnumVal ord="4">sbo-with-enhanced-security</EnumVal>
          </EnumType>
          <EnumType id="OrCatEnum">
            <EnumVal ord="0">not-supported</EnumVal>
            <EnumVal ord="2">station-control</EnumVal>
          </EnumType>
        </DataTypeTemplates>
        """;

    private static string Ied(string fcdaAttrs, string reportAttrs) => $$"""
        <Communication>
          <SubNetwork name="StationBus">
            <ConnectedAP iedName="IED1" apName="S1">
              <Address><P type="IP">192.168.1.10</P></Address>
            </ConnectedAP>
          </SubNetwork>
        </Communication>
        <IED name="IED1" manufacturer="ACME" type="RelayX">
          <AccessPoint name="S1">
            <Server>
              <LDevice inst="PROT">
                <LN0 lnClass="LLN0" lnType="LLN0Type" inst="">
                  <DataSet name="DS1">
                    <FCDA {{fcdaAttrs}}/>
                  </DataSet>
                  <ReportControl name="RCB1" datSet="DS1" {{reportAttrs}}>
                    <TrgOps dchg="true" qchg="true" dupd="false" period="true" gi="true"/>
                    <RptEnabled max="2"/>
                  </ReportControl>
                </LN0>
                <LN prefix="" lnClass="XCBR" lnType="XCBRType" inst="1">
                  <DOI name="Pos">
                    <DAI name="ctlModel"><Val>4</Val></DAI>
                  </DOI>
                </LN>
                <LN prefix="" lnClass="ATCC" lnType="ATCCType" inst="1"/>
              </LDevice>
            </Server>
          </AccessPoint>
        </IED>
        """;

    [Fact]
    public void Edition1_NoVersionAttribute_FcdaWithoutLdInst()
    {
        // ED1: SCL 無 version 屬性、FCDA 省略 ldInst、buffered 用 1/0
        string scl = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <SCL xmlns="http://www.iec.ch/61850/2003/SCL">
              <Header id="test" version="1" revision="0"/>
              {Ied("""prefix="" lnClass="XCBR" lnInst="1" doName="Pos" fc="ST" """, """buffered="1" rptID="RCB1" """)}
              {Templates}
            </SCL>
            """;
        var doc = Load(scl);
        Assert.Equal(SclEdition.Edition1, doc.Edition);
        var report = Assert.Single(doc.Reports);
        Assert.True(report.Buffered);
        Assert.Equal("PROT", report.Members[0].LdInst);
        var points = doc.ExpandDataSet(report);
        Assert.Contains(points, p => p.DaReference == "IED1PROT/XCBR1.Pos.stVal");
    }

    [Fact]
    public void Edition2_RevisionA()
    {
        string scl = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <SCL xmlns="http://www.iec.ch/61850/2006/SCL" version="2007" revision="A">
              <Header id="test" version="1" revision="0"/>
              {Ied("""ldInst="PROT" prefix="" lnClass="XCBR" lnInst="1" doName="Pos" fc="ST" """, """buffered="true" rptID="RCB1" confRev="1" """)}
              {Templates}
            </SCL>
            """;
        var doc = Load(scl);
        Assert.Equal(SclEdition.Edition2, doc.Edition);
        Assert.Single(doc.Reports);
        Assert.Equal("192.168.1.10", doc.Ieds[0].Ip);
    }

    [Fact]
    public void Edition21_RevisionB()
    {
        string scl = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <SCL xmlns="http://www.iec.ch/61850/2006/SCL" version="2007" revision="B" release="4">
              <Header id="test" version="1" revision="0"/>
              {Ied("""ldInst="PROT" prefix="" lnClass="XCBR" lnInst="1" doName="Pos" fc="ST" """, """buffered="true" rptID="RCB1" confRev="1" indexed="true" """)}
              {Templates}
            </SCL>
            """;
        var doc = Load(scl);
        Assert.Equal(SclEdition.Edition21, doc.Edition);
        Assert.Single(doc.Reports);
    }

    [Fact]
    public void ControlPoints_DigitalAndAnalog_WithCtlModel()
    {
        string scl = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <SCL xmlns="http://www.iec.ch/61850/2006/SCL" version="2007" revision="B" release="4">
              {Ied("""ldInst="PROT" prefix="" lnClass="XCBR" lnInst="1" doName="Pos" fc="ST" """, """buffered="true" rptID="RCB1" """)}
              {Templates}
            </SCL>
            """;
        var doc = Load(scl);
        Assert.Equal(3, doc.ControlPoints.Count);

        var pos = doc.ControlPoints.Single(c => c.DoName == "Pos");
        Assert.Equal("IED1PROT/XCBR1.Pos", pos.Reference);
        Assert.Equal("DPC", pos.Cdc);
        Assert.Equal(4, pos.CtlModel);
        Assert.True(pos.RequiresSbo);
        Assert.True(pos.EnhancedSecurity);
        Assert.False(pos.IsAnalog);

        var blk = doc.ControlPoints.Single(c => c.DoName == "BlkOpn");
        Assert.Equal(1, blk.CtlModel); // DOType 預設值

        var tap = doc.ControlPoints.Single(c => c.DoName == "TapChg");
        Assert.Equal("APC", tap.Cdc);
        Assert.True(tap.IsAnalog);
        Assert.Equal(3, tap.CtlModel);
    }

    [Fact]
    public void ControlPoints_CtlModelEnumText()
    {
        // 現場 CID 的 ctlModel Val 常是 Enum 文字而非數字
        string scl = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <SCL xmlns="http://www.iec.ch/61850/2006/SCL" version="2007" revision="A">
              <IED name="IED1" manufacturer="ACME" type="RelayX">
                <AccessPoint name="S1"><Server><LDevice inst="PROT">
                  <LN0 lnClass="LLN0" lnType="LLN0Type" inst="">
                    <DOI name="Mod"><DAI name="ctlModel"><Val>status-only</Val></DAI></DOI>
                  </LN0>
                  <LN prefix="" lnClass="XCBR" lnType="XCBRType" inst="1">
                    <DOI name="Pos"><DAI name="ctlModel"><Val>sbo-with-enhanced-security</Val></DAI></DOI>
                    <DOI name="BlkOpn"><DAI name="ctlModel"><Val>direct-with-normal-security</Val></DAI></DOI>
                  </LN>
                </LDevice></Server></AccessPoint>
              </IED>
              {Templates}
            </SCL>
            """;
        var doc = Load(scl);
        Assert.Equal(2, doc.ControlPoints.Count); // Mod status-only 不列入
        Assert.Equal(4, doc.ControlPoints.Single(c => c.DoName == "Pos").CtlModel);
        Assert.Equal(1, doc.ControlPoints.Single(c => c.DoName == "BlkOpn").CtlModel);
    }

    [Fact]
    public void LdName_OverridesMmsDomain()
    {
        // Ed2 functional naming：LDevice 有 ldName 時，MMS domain 為 ldName 而非 IED name + inst
        string ied = Ied("""ldInst="PROT" prefix="" lnClass="XCBR" lnInst="1" doName="Pos" fc="ST" """, """buffered="true" rptID="RCB1" """)
            .Replace("""<LDevice inst="PROT">""", """<LDevice inst="PROT" ldName="BAY1_PROT">""");
        string scl = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <SCL xmlns="http://www.iec.ch/61850/2006/SCL" version="2007" revision="B" release="4">
              {ied}
              {Templates}
            </SCL>
            """;
        var doc = Load(scl);

        Assert.Equal("BAY1_PROT/XCBR1.Pos", doc.ControlPoints.Single(c => c.DoName == "Pos").Reference);

        var report = Assert.Single(doc.Reports);
        Assert.Equal("PROT", report.LdInst);
        Assert.Equal("BAY1_PROT", report.LdDomain);
        Assert.Contains(doc.ExpandDataSet(report), p => p.DaReference == "BAY1_PROT/XCBR1.Pos.stVal");
    }

    [Fact]
    public void NoLdName_DomainIsIedNamePlusInst()
    {
        string scl = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <SCL xmlns="http://www.iec.ch/61850/2006/SCL" version="2007" revision="B" release="4">
              {Ied("""ldInst="PROT" prefix="" lnClass="XCBR" lnInst="1" doName="Pos" fc="ST" """, """buffered="true" rptID="RCB1" """)}
              {Templates}
            </SCL>
            """;
        var doc = Load(scl);
        Assert.Equal("IED1PROT", Assert.Single(doc.Reports).LdDomain);
    }
}
