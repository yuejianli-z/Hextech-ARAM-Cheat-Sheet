using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal sealed partial class RuneLibrary {
    sealed class Plan {
        public string id {get;set;}
        public int heroId {get;set;}
        public string title {get;set;}
        public string how {get;set;}
        public bool enabled {get;set;}
        public bool isDefault {get;set;}
        public List<int> runes {get;set;}
        public List<int> backup {get;set;}
        public List<int> items {get;set;}
        public List<int> itemAlternatives {get;set;}
        public Plan(){
            id=title=how="";runes=new List<int>();backup=new List<int>();items=new List<int>();itemAlternatives=new List<int>();
        }
        internal List<int> Slots(int n){return n==0?runes:n==1?backup:n==2?items:itemAlternatives;}
        internal RuneBuild Build(){
            return new RuneBuild{Id=id,HeroId=heroId,Title=title,How=how,Credit="我的套路",Core=runes.ToArray(),
                Backup=backup.ToArray(),Items=items.ToArray(),Alternatives=itemAlternatives.ToArray()};
        }
    }
    sealed class PrivateBook {
        public int version {get;set;}
        public List<Plan> routes {get;set;}
        public PrivateBook(){version=1;routes=new List<Plan>();}
    }
    readonly string myFile=Path.Combine(Program.Profile,"personal-playbooks.json");
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=8*1024*1024};
    List<Plan> mine=new List<Plan>();
    byte[] loaded;
    string selectionTitle;
    Plan edit;
    TextBox titleField,howField;
    TextBlock error;
    CheckBox makeDefault;
    StackPanel groups;
    Button changeHero,remove;
    int slot;
    static readonly string[] fieldNames={"核心符文","备选符文","出装顺序","备选装备"};
    static readonly int[] max=new[]{4,8,6,6};
    static int PositiveId(XmlElement value){
        int id;
        if(value==null || value.GetAttribute("type")!="number" ||
           !Int32.TryParse(value.InnerText,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out id) || id<=0)
            throw new InvalidDataException();
        return id;
    }
    static List<Plan> ReadBook(byte[] bytes){
        // The permissive serializer fills missing members and coerces strings.
        // Reject ambiguous or newer files before allowing a rewrite.
        var root=ShortcutSettings.ReadProfileObject(bytes,new XmlDocument());
        var routes=ShortcutSettings.Member(root,"routes");
        if(root.ChildNodes.Count!=2 || PositiveId(ShortcutSettings.Member(root,"version"))!=1 || routes==null || routes.GetAttribute("type")!="array")
            throw new InvalidDataException();
        var plans=new List<Plan>();
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(XmlElement row in routes.ChildNodes){
            if(row.GetAttribute("type")!="object")throw new InvalidDataException();
            var plan=new Plan();
            foreach(XmlElement field in row.ChildNodes){
                string name=ShortcutSettings.JsonName(field),type=field.GetAttribute("type"),value=field.InnerText;
                switch(name){
                    case "heroId":plan.heroId=PositiveId(field);break;
                    case "id":case "title":case "how":
                        if(type!="string")throw new InvalidDataException();
                        if(name=="id")plan.id=value;
                        else if(name=="title")plan.title=value;
                        else plan.how=value;
                        break;
                    case "enabled":case "isDefault":
                        if(type!="boolean")throw new InvalidDataException();
                        if(name=="enabled")plan.enabled=value=="true";
                        else plan.isDefault=value=="true";
                        break;
                    case "runes":case "backup":case "items":case "itemAlternatives":
                        if(type!="array")throw new InvalidDataException();
                        var list=plan.Slots(name=="runes"?0:name=="backup"?1:name=="items"?2:3);
                        foreach(XmlElement item in field.ChildNodes)list.Add(PositiveId(item));
                        break;
                    default:throw new InvalidDataException();
                }
            }
            if(plan.heroId<=0 || String.IsNullOrWhiteSpace(plan.title) ||
               !System.Text.RegularExpressions.Regex.IsMatch(plan.id,@"\Auser-[A-Za-z0-9-]{1,64}\z") || !ids.Add(plan.id))
                throw new InvalidDataException();
            plans.Add(plan);
        }
        return plans;
    }
    bool unreadable;
    void LoadMine(){
        try {
            byte[] current=File.Exists(myFile)?File.ReadAllBytes(myFile):null;
            if(!unreadable && loaded!=null && current!=null && loaded.SequenceEqual(current))return;
            mine=current==null?new List<Plan>():ReadBook(current);
            loaded=current;unreadable=false;
        } catch(Exception e) {
            Program.Log("private book: "+e.GetType().Name);mine=new List<Plan>();unreadable=true;
        }
    }
    bool Stale(Plan p){
        return p.runes.Concat(p.backup).Any(i=>!data.Runes.ContainsKey(i))||
               p.items.Concat(p.itemAlternatives).Any(i=>!data.Items.ContainsKey(i));
    }
    List<RuneBuild> Builds(int heroId){
        return mine.Where(p=>p.heroId==heroId)
            .OrderByDescending(p=>p.isDefault).Select(p=>p.Build())
            .Concat(data.Routes.Where(r=>r.HeroId==heroId).OrderBy(r=>r.IsStats)).ToList();
    }
    bool IsMine(RuneBuild r){return r.Id.StartsWith("user-",StringComparison.Ordinal);}
    string Origin(RuneBuild r){
        if(IsMine(r)){
            var p=mine.First(i=>i.id==r.Id);
            return "我的套路   ·   "+(Stale(p)?"需更新":!p.enabled?"草稿":p.isDefault?"英雄默认":"已上场");
        }
        return r.Archived?"历史资料":r.IsStats?"统计组合   ·   按持有胜率排序":"收录玩法"+(String.IsNullOrWhiteSpace(r.Credit)?"":"    "+r.Credit);
    }
    void BeginEdit(RuneBuild from,bool duplicate){
        if(edit!=null || (from!=null && from.Archived))return;
        if(updateActive!=null && updateActive()){count.Text="助手正在更新，请稍后编辑";return;}
        if(unreadable){count.Text="个人文件无法读取，已保护原文件";return;}
        bool existing=from!=null && !duplicate;
        edit=new Plan{id=existing?from.Id:"user-"+Guid.NewGuid().ToString("N"),heroId=selectedHero};
        if(from!=null){
            edit.heroId=from.HeroId;
            edit.title=from.Title??"";
            if(duplicate)edit.title=edit.title.Substring(0,Math.Min(15,edit.title.Length))+"·自定";
            edit.how=from.How??"";
            edit.runes.AddRange(from.Core);edit.backup.AddRange(from.Backup);
            edit.items.AddRange(from.Items);edit.itemAlternatives.AddRange(from.Alternatives);
            edit.isDefault=existing&&mine.First(p=>p.id==from.Id).isDefault;
        }
        foreach(var b in tabs)b.IsEnabled=false;
        addRoute.IsEnabled=false;
        Page();
        var header=RuneUI.Row(-1,0,0);
        Put(header,Txt(existing?"编辑套路":duplicate?"复制为我的套路":"新建套路",25,White,true));
        if(existing){
            remove=B("删除",()=>{if(remove.Tag==null){remove.Tag=true; remove.Content="确认删除";}else SavePlan(false,true);},"DeletePlan",false,true);
            remove.Foreground=RuneUI.Ink("#E4AE9B");Put(header,remove,1);
        }
        Put(header,B("取消",()=>Finish(null),"CancelPlan",false,true),2);
        content.Children.Add(header);
        var form=RuneUI.Row(164,79,-1);form.Margin=new Thickness(0,7,0,4);
        changeHero=B("",()=>Pick(-1),"PickHero");changeHero.Padding=new Thickness(8,3,8,3);changeHero.Margin=new Thickness(0,0,12,0);
        Put(form,changeHero);Put(form,Txt("套路名称",13,Muted),1);
        titleField=RuneUI.Field(18,"套路名称，最多 18 字");titleField.Name="PlanTitle";
        titleField.Text=edit.title.Substring(0,Math.Min(edit.title.Length,18));Put(form,titleField,2);
        content.Children.Add(form);
        content.Children.Add(Note("点分组后从左侧添加，点图标移除。右键点装备可前移。",Muted,4));
        groups=new StackPanel();content.Children.Add(groups);
        var desc=RuneUI.Row(85,-1);desc.Margin=new Thickness(0,9,0,0);
        Put(desc,Txt("一句玩法",13,Muted));
        howField=RuneUI.Field(120,"一句玩法，可不填，最多 120 字");howField.Name="PlanHow";
        string clean=String.Join(" ",edit.how.Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
        howField.Text=clean.Substring(0,Math.Min(clean.Length,120));Put(desc,howField,1);content.Children.Add(desc);
        var footer=RuneUI.Row(-1,0,0);footer.Margin=new Thickness(0,7,0,0);
        makeDefault=new CheckBox{Content="设为该英雄的默认套路",Style=(Style)view.FindResource("Check"),
            FontSize=15,IsChecked=edit.isDefault,VerticalAlignment=VerticalAlignment.Center,Name="DefaultPlan"};
        Put(footer,makeDefault);
        var draft=B("存为草稿",()=>SavePlan(false,false),"SaveDraft");draft.Margin=new Thickness(0,0,9,0);
        Put(footer,draft,1);Put(footer,B("保存并上场",()=>SavePlan(true,false),"SavePlan",true),2);content.Children.Add(footer);
        error=Note("仅保存在本机。每位英雄最多同时启用 4 套个人套路。",Muted,8);content.Children.Add(error);
        Pick(from==null?-1:0);
    }
    void Warning(string t){error.Foreground=RuneUI.Ink("#E4AE9B");error.Text=t;}
    void Pick(int group) {
        slot=group;
        selectionTitle=slot<0?"选择英雄":fieldNames[slot];
        Search(slot<0?"搜索英雄":slot<2?"搜索符文":"搜索装备");DrawGroups();
    }
    void EditorOptions(string q) {
        var options=(slot<0?data.Heroes:slot<2?data.Runes:data.Items).Values
            .Where(v=>slot<0?MatchHero(v,q):slot<2?MatchRune(v,q):Match(q,v.Name,v.Alias,v.Tier,v.Id.ToString()))
            .OrderByDescending(e=>slot<0?e.Games:slot>1?0:(data.Pair(edit.heroId,e.Id)??new RunePair()).Games).ThenBy(e=>e.Name);
        foreach(var option in options){
            int group=slot;
            var pair=group>=0&&group<2?data.Pair(edit.heroId,option.Id):null;
            string sub=group<0?option.Title:group<2?option.Tier+(pair==null?"":"  ·  "+Games(pair.Games)):"添加到"+selectionTitle;
            string value=group<0?Percent(option.Wr):pair==null?"":Percent(pair.Wr)+(pair.Low?" !":"");
            entries.Add(()=>AddResult(option,option.Name,sub,value,group<0?option.Id==edit.heroId:edit.Slots(group).Contains(option.Id),delegate{
                if(group<0){edit.heroId=option.Id;Pick(0);return;}
                var dest=edit.Slots(group);
                if(dest.Count>=max[group]){Warning(fieldNames[group]+"已满，请先移除一项。");return;}
                if(group<2 && (edit.runes.Contains(option.Id)||edit.backup.Contains(option.Id))){Warning("这枚符文已在核心或备选里。");return;}
                dest.Add(option.Id);
                error.Text="添加成功   ·   "+option.Name;error.Foreground=RuneUI.Ink(Teal);
                DrawGroups();
            }));
        }
    }
    void DrawGroups(){
        groups.Children.Clear();
        foreach(var button in results.Children.OfType<Button>()){
            var entry=button.DataContext as RuneEntry;
            if(entry!=null)SelectResult(button,slot<0?entry.Id==edit.heroId:edit.Slots(slot).Contains(entry.Id));
        }
        var hero=data.Heroes[edit.heroId];
        var face=RuneUI.Line();face.Children.Add(RuneUI.Icon(hero,24));var name=Txt("  "+hero.Name+"  ›",15,White,true);name.MaxWidth=94;face.Children.Add(name);changeHero.Content=face;
        for(int i=0;i<4;i++){
            int group=i;
            var row=RuneUI.Row(130,-1);row.Height=48;
            var ids=edit.Slots(i);
            var pick=B(fieldNames[i]+"   "+ids.Count+" / "+max[i],()=>Pick(group),"Group"+i,slot==i);
            pick.Padding=new Thickness(8,6,8,6);pick.Margin=new Thickness(0,0,12,0);pick.VerticalAlignment=VerticalAlignment.Center;Put(row,pick);
            var slots=RuneUI.Line();
            for(int j=0;j<max[i];j++){
                int pos=j;
                var id=pos<ids.Count?ids[pos]:0;
                RuneEntry entry=null;
                if(id>0)(i<2?data.Runes:data.Items).TryGetValue(id,out entry);
                object image=id==0?(object)Txt("+",15,slot==i?Gold:"#5B5A56"):entry==null?(object)Txt("失效",12,"#E4AE9B"):RuneUI.Icon(entry,36);
                var chip=B(image,delegate{
                    if(pos<ids.Count)ids.RemoveAt(pos);
                    if(slot!=group)Pick(group);else DrawGroups();
                });
                chip.Name="Slot"+i+"_"+j;
                chip.Padding=new Thickness(0);chip.Width=chip.Height=38;chip.Margin=new Thickness(0,0,7,0);chip.VerticalAlignment=VerticalAlignment.Center;
                chip.BorderBrush=RuneUI.Ink(slot==i?"#C8AA6E":"#785A28");
                chip.ToolTip=entry==null?fieldNames[i]:entry.Name+"  ·  点击移除"+(i>=2&&pos>0?"，右键前移":"");
                if(i>=2 && pos>0 && pos<ids.Count)chip.PreviewMouseRightButtonDown+=(sender,args)=>{
                    ids.RemoveAt(pos);ids.Insert(pos-1,id);args.Handled=true;DrawGroups();
                };
                slots.Children.Add(chip);
            }
            Put(row,slots,1);groups.Children.Add(row);
        }
    }
    internal Action<bool> PlanSaveError { get; set; }
    // The game reader folds whitespace and skips non-printable plans. Check
    // whole code points, including emoji outside the BMP, before writing.
    static bool HasHiddenText(string text){
        for(int i=0;i<text.Length;i++){
            if(Char.IsWhiteSpace(text[i]))continue;
            switch(Char.GetUnicodeCategory(text,i)){
                case System.Globalization.UnicodeCategory.Control:
                case System.Globalization.UnicodeCategory.Format:
                case System.Globalization.UnicodeCategory.PrivateUse:
                case System.Globalization.UnicodeCategory.Surrogate:
                    return true;
            }
            if(Char.IsSurrogatePair(text,i))i++;
        }
        return false;
    }
    void SavePlan(bool enable,bool delete){
        edit.title=titleField.Text.Trim();edit.how=howField.Text.Trim();
        edit.enabled=enable; edit.isDefault=enable && makeDefault.IsChecked==true;
        if(!delete){
            if(edit.title.Length==0||edit.title.Length>18){Warning("请填写 1 至 18 个字的套路名。");titleField.Focus();return;}
            if(edit.how.Length>120){Warning("玩法说明最多 120 字。");return;}
            if(HasHiddenText(edit.title)){Warning("套路名含不可见字符，请重新输入名称。");titleField.Focus();return;}
            if(HasHiddenText(edit.how)){Warning("玩法说明含不可见字符，请重新输入说明。");howField.Focus();return;}
            if(enable && edit.runes.Count==0){Warning("请先添加一枚核心符文，或存为草稿。");Pick(0);return;}
            if(enable && Stale(edit)){Warning("请移除本期失效的符文或装备。");return;}
            if(edit.runes.Concat(edit.backup).Distinct().Count()!=edit.runes.Count+edit.backup.Count){Warning("核心和备选符文不能重复。");return;}
            if(enable && mine.Count(v=>v.id!=edit.id&&v.heroId==edit.heroId&&v.enabled)>=4){Warning("已有 4 套上场，请先把其中一套存为草稿。");return;}
        }
        string tmp=myFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            var next=json.Deserialize<List<Plan>>(json.Serialize(mine));
            next.RemoveAll(r=>r.id==edit.id);
            if(!delete){
                if(edit.isDefault)foreach(var plan in next.Where(p=>p.heroId==edit.heroId))plan.isDefault=false;
                next.Insert(0,edit);
            }
            byte[] output=new UTF8Encoding(false,true).GetBytes(json.Serialize(new PrivateBook{routes=next}));
            File.WriteAllBytes(tmp,output);
            if(!ShortcutSettings.CommitProfile(myFile,tmp,loaded,myFile+".bak")){
                Warning("个人套路文件已变更，请重新打开数据库后再编辑。");return;
            }
            loaded=output;mine=next;
        }catch(Exception ex){
            Program.Log("save plan: "+ex.GetType().Name);
            Warning("保存失败，原文件已保留，请稍后重试。");
            if(PlanSaveError!=null)PlanSaveError(true);
            return;
        }
        finally {try {if(File.Exists(tmp))File.Delete(tmp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        if(PlanSaveError!=null)PlanSaveError(false);
        Finish(delete?"":edit.id);
    }
    void Finish(string id){
        int hero=edit.heroId;
        edit=null;foreach(var b in tabs)b.IsEnabled=true;
        top.IsEnabled=true;addRoute.IsEnabled=true;
        if(id!=null){selectedHero=hero;routeId=id;}
        Jump(data.Heroes[selectedHero],false);
    }
}
