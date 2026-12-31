from pathlib import Path
root=Path(__file__).resolve().parents[1]
cad=root/'src'/'HNL.VXT.AutoCAD'
def read(n):return (cad/n).read_text(encoding='utf-8-sig')
resources=read('VxtCadResources.cs')
session=read('VxtSession.cs')
commands=read('VxtCommands.cs')
create=read('VxtCreateEngine.cs')
manual=read('VxtManualExistingEngine.cs')
wall=read('DraftWallDynamicBlock.cs')
draft=read('DraftCadRuntime.cs')
preview=read('VxtTransientPreview.cs')
lay=read('LayInCadRuntime.cs')
assert 'picked.LayerId' in resources and 'found!=br.LayerId' in resources
assert 'RequireSourceLayer(tr,picked.LayerId)' in resources
assert 'Layer Block mẫu khóa/tắt/đóng băng/xref' in resources
assert 'RememberBlockLayerSample(target.ToString(),blockId,br.ObjectId)' in commands
assert '_blockLayerSamples.Clear()' in session
assert 'VxtCadResources.EnsureAll(db,tr,settings,!mainSourceLayer.IsNull,!furringSourceLayer.IsNull,!hangerSourceLayer.IsNull)' in create
for role in ('main','furring','hanger'):
    assert f'!{role}SourceLayer.IsNull?{role}SourceLayer:' in create
assert 'VxtCadResources.ApplyBlockLayer(db,tr,br,layerId);' in create
assert 'VxtCadResources.ApplyBlockLayer(db,tr,br,hangerLayer);' in create
assert 'resolvedHangerLayer.IsNull?layerTable[settings.HangerLayer]:resolvedHangerLayer' in manual
assert 'now.LayerId!=sample.LayerId' in wall
assert 'VxtCadResources.RequireSourceLayer(tr,sample.LayerId)' in wall
assert 'DraftWallDynamicBlock.Append(path,member.Sample,ms,tr,db,byLayerType)' in draft
assert 'else AppendOnLayer(PathEntity(path,db),Layer(path.OutputKind,path.LayerIndex,path.FrameRow)' in draft
assert 'UseSample("Main"' in preview and 'UseSample("Furring"' in preview and 'UseSample("Hanger"' in preview
assert 'Style(shape,settings.Layer(' not in preview
assert 'RememberBlockLayerSample(startMarker?"LayInMarker":"LayInHanger",id,br.ObjectId)' in lay
assert 'VxtCadResources.VerifyBlockLayerFixture(db,tr)' in lay
assert '!hangerSourceLayer.IsNull?hangerSourceLayer:' in lay and '!markerSourceLayer.IsNull?markerSourceLayer:' in lay
print('HCF block layer preservation source contracts PASS (native QA pending)')
