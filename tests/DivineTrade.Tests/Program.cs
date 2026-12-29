// SPDX-License-Identifier: GPL-3.0-only
using DivineTrade.Core;
using DivineTrade.Windows;
using System.Text.Json;
using System.Text.Json.Nodes;
if(args is ["--verify-update",var directory])
{
    var feed=Path.Combine(directory,"releases.win.json");
    var bytes=File.ReadAllBytes(feed);
    UpdateTrust.Verify(Environment.GetEnvironmentVariable("UpdatePublicKey")??throw new InvalidDataException("Missing verification key."),bytes,File.ReadAllBytes(feed+".sig"));
    using var doc=JsonDocument.Parse(bytes);
    var asset=doc.RootElement.GetProperty("Assets").EnumerateArray().Single();
    string file=asset.GetProperty("FileName").GetString()!;
    string hash=asset.GetProperty("SHA256").GetString()!;
    long size=asset.GetProperty("Size").GetInt64();
    UpdateTrust.CheckMetadata(asset.GetProperty("PackageId").GetString()!,file,hash,size);
    using var stream=File.OpenRead(Path.Combine(directory,file));
    UpdateTrust.VerifyPackage(stream,hash,size);
    Console.WriteLine("Verified signed update feed and full package.");
    return;
}
if(args is ["--review-proposal",var output])
{
    var starter=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"data","community-rules.json"));
    var editor=new CommunityRuleEditorDraft(starter,starter);
    var id=editor.AddSharedRule(RuleProposal.ReadBody(Console.In.ReadToEnd()));
    var json=editor.ShareRule(id);
    using var file=new StreamWriter(new FileStream(output,FileMode.CreateNew));
    file.Write(json);
    Console.WriteLine("Validated one disabled draft for review. Check credit, links and conditions before approval.");
    return;
}
if(args is ["--verify-community",var package])
{
    CommunityUpdates.VerifyFile(package,Path.Combine(AppContext.BaseDirectory,"data","community-rules.json"));
    Console.WriteLine("Validated community release.");
    return;
}

new RegressionSuite().Run(args);
