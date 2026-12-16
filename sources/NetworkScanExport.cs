using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Xml;
internal sealed class InventorySheet {
    public string Name, Title, Subtitle;
    public string[] Columns;
    public int[] Widths;
    public IEnumerable<string[]> Rows;
}
public static class NetworkScanExport {
    public static readonly string[] Headers=NetworkScanEngine.Headers;
    static void Entry(ZipArchive zip,string path,string content) { using(var writer=new StreamWriter(zip.CreateEntry(path).Open(),new System.Text.UTF8Encoding(false))) writer.Write(content); }
    public static void Save(string path,List<NetworkScanDevice> devices,string range) {
        SaveWorkbook(path,new InventorySheet {
            Name="Inventaire", Title="DeskRelay — Scan Réseau",
            Subtitle="Plage : "+range+" | Export : "+DateTime.Now.ToString("dd/MM/yyyy HH:mm")+" | "+devices.Count+" adresses contrôlées",
            Columns=Headers, Widths=new[]{27,18,32,48,15,27,26,42,65,85,50,28,27,80,90},
            Rows=devices.Select(device=>device.Cells())
        });
    }
    internal static void SaveWorkbook(string path,params InventorySheet[] sheets) {
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            Write(temp,sheets);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
    private static void Write(string path,InventorySheet[] sheets) {
        using(var file=File.Create(path)) using(var zip=new ZipArchive(file,ZipArchiveMode.Create)) {
            string worksheetTypes=String.Concat(sheets.Select((sheet,i)=>"<Override PartName=\"/xl/worksheets/sheet"+(i+1)+".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>"));
            string worksheetLinks=String.Concat(sheets.Select((sheet,i)=>"<Relationship Id=\"rId"+(i+1)+"\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet"+(i+1)+".xml\"/>"));
            string worksheetNames=String.Concat(sheets.Select((sheet,i)=>"<sheet name=\""+System.Security.SecurityElement.Escape(sheet.Name)+"\" sheetId=\""+(i+1)+"\" r:id=\"rId"+(i+1)+"\"/>"));
            Entry(zip,"[Content_Types].xml","<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>"+worksheetTypes+"<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
            Entry(zip,"_rels/.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Entry(zip,"xl/workbook.xml","<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><bookViews><workbookView/></bookViews><sheets>"+worksheetNames+"</sheets></workbook>");
            Entry(zip,"xl/_rels/workbook.xml.rels","<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"+worksheetLinks+"<Relationship Id=\"rId"+(sheets.Length+1)+"\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
            Entry(zip,"xl/styles.xml","<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><fonts count=\"3\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><color rgb=\"FFFFFFFF\"/><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"18\"/><color rgb=\"FF177DA0\"/><name val=\"Calibri\"/></font></fonts><fills count=\"4\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF177DA0\"/><bgColor indexed=\"64\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFF0F6FA\"/><bgColor indexed=\"64\"/></patternFill></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs><cellXfs count=\"4\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment vertical=\"top\" wrapText=\"1\"/></xf><xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"0\" xfId=\"0\"/><xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/><xf numFmtId=\"0\" fontId=\"0\" fillId=\"3\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment vertical=\"top\" wrapText=\"1\"/></xf></cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>");
            for(int sheetIndex=0;sheetIndex<sheets.Length;sheetIndex++) {
                var sheet=sheets[sheetIndex];
                using(var stream=zip.CreateEntry("xl/worksheets/sheet"+(sheetIndex+1)+".xml").Open()) using(var x=XmlWriter.Create(stream,new XmlWriterSettings { Encoding=new System.Text.UTF8Encoding(false) })) {
                    x.WriteStartElement("worksheet","http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                    x.WriteStartElement("sheetViews"); x.WriteStartElement("sheetView"); x.WriteAttributeString("workbookViewId","0"); x.WriteStartElement("pane"); x.WriteAttributeString("ySplit","4"); x.WriteAttributeString("topLeftCell","A5"); x.WriteAttributeString("activePane","bottomLeft"); x.WriteAttributeString("state","frozen"); x.WriteEndElement(); x.WriteEndElement(); x.WriteEndElement();
                    x.WriteStartElement("cols"); int[] widths=sheet.Widths; for(int i=0;i<widths.Length;i++) { x.WriteStartElement("col"); x.WriteAttributeString("min",(i+1).ToString()); x.WriteAttributeString("max",(i+1).ToString()); x.WriteAttributeString("width",widths[i].ToString()); x.WriteAttributeString("customWidth","1"); x.WriteEndElement(); } x.WriteEndElement();
                    x.WriteStartElement("sheetData");
                    Row(x,1,new[]{sheet.Title},2);Row(x,2,new[]{sheet.Subtitle},0);Row(x,4,sheet.Columns,1);
                    int lastRow=4;
                    foreach(var cells in sheet.Rows) {
                        if(lastRow>=1048576)throw new InvalidOperationException("La feuille "+sheet.Name+" dépasse la capacité d’Excel.");
                        lastRow++;
                        int lines=cells.Select((cell,i)=>(cell??"").Split('\n').Sum(line=>Math.Max(1,(line.Length+widths[i]-1)/widths[i]))).Max();
                        Row(x,lastRow,cells,lastRow%2==1?0:3,Math.Min(390,Math.Max(22,lines*16+6)));
                    }
                    x.WriteEndElement();
                    x.WriteStartElement("autoFilter");x.WriteAttributeString("ref","A4:"+Column(sheet.Columns.Length-1)+lastRow);x.WriteEndElement();
                    x.WriteStartElement("mergeCells");x.WriteAttributeString("count","2");
                    foreach(int row in new[]{1,2}){x.WriteStartElement("mergeCell");x.WriteAttributeString("ref","A"+row+":"+Column(sheet.Columns.Length-1)+row);x.WriteEndElement();}
                    x.WriteEndElement();x.WriteEndElement();
                }
            }
        }
    }
    static string Column(int index) {
        string name="";
        do {name=(char)('A'+index%26)+name;index=index/26-1;} while(index>=0);
        return name;
    }
    static void Row(XmlWriter x,int index,string[] cells,int style,int height=28) {
        x.WriteStartElement("row"); x.WriteAttributeString("r",index.ToString()); x.WriteAttributeString("ht",height.ToString()); x.WriteAttributeString("customHeight","1");
        for(int i=0;i<cells.Length;i++) { x.WriteStartElement("c"); x.WriteAttributeString("r",Column(i)+index); x.WriteAttributeString("t","inlineStr"); x.WriteAttributeString("s",style.ToString()); x.WriteStartElement("is"); x.WriteElementString("t",Clean(cells[i]??"")); x.WriteEndElement(); x.WriteEndElement(); } x.WriteEndElement();
    }
    static string Clean(string text) { return new string(text.Where(c=>XmlConvert.IsXmlChar(c)).Take(32767).ToArray()); }
}




