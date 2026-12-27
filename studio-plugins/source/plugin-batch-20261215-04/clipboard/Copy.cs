using MaterialEditorAPI;
internal static class CopySupplement {
    static int ExtraCount(CopyContainer src) {
        return src.MaterialKeywordPropertyList.Count + src.MaterialVectorPropertyList.Count + src.MaterialCubemapPropertyList.Count + src.ProjectorPropertyList.Count;
    }
    static void Complete(CopyContainer src, CopyContainer dst) {
        for(int i=0; i<src.MaterialVectorPropertyList.Count; i++){
            var e=src.MaterialVectorPropertyList[i];
            dst.MaterialVectorPropertyList.Add(new CopyContainer.MaterialVectorProperty(e.Property,e.Value));
        }
        for(int i=0; i<src.MaterialCubemapPropertyList.Count; i++){
            var e=src.MaterialCubemapPropertyList[i];
            dst.MaterialCubemapPropertyList.Add(new CopyContainer.MaterialCubemapProperty(e.Property,e.Data==null?null:(byte[])e.Data.Clone()));
        }
        for(int i=0; i<src.ProjectorPropertyList.Count; i++){
            var e=src.ProjectorPropertyList[i];
            dst.ProjectorPropertyList.Add(new CopyContainer.ProjectorProperty(e.Property,e.Value));
        }
    }
}
