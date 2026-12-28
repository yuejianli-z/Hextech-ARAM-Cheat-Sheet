using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

internal static partial class ManagedRetirement {
    // Only the two folders named in the confirmation UI. Never walk subfolders,
    // arbitrary drives, browser history or values supplied by installer arguments.
    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr suggestion);
    static string DownloadsFolder() {
        Guid id=new Guid("374DE290-123F-4565-9164-39C4925E467B");
        IntPtr text=IntPtr.Zero;
        try {
            int error=SHGetKnownFolderPath(ref id,0x4000,IntPtr.Zero,out text);
            if(error!=0)Marshal.ThrowExceptionForHR(error);
            return Marshal.PtrToStringUni(text);
        } finally { if(text!=IntPtr.Zero)Marshal.FreeCoTaskMem(text); }
    }
    static readonly Regex DownloadName=new Regex(
        @"\A(?:HextechAssistant|海斗小抄|海克斯符文助手|海克斯助手)(?:[-_ ]v?[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4})?(?: ?\([0-9]{1,5}\))?\.exe\z",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    // Local catalogue of builds predating the current managed-install record.
    // Used only on explicit uninstall. Do not normalize the actual 0.0.100+
    // labels or accept a missing manifest as authority for deleting a cache.
    static IEnumerable<Stamp> EarlyReleaseStamps() {
        yield return new Stamp {Label="0.0.86", Exe="200412916c6db9c639fcc638230cd0ba2cd52e73ab70fc827b75426dac3f5384"};
        yield return new Stamp {Label="0.0.87", Exe="6504081395dcfe59e7c48213e2d33bf63c388d83646077b01d8987223532ffd6", Id="4e4cd891b4191d95b83a7fc3adab4cdfbfbde2b5d1269e92d643af74035516c2"};
        yield return new Stamp {Label="0.0.88", Exe="1a0a0e4daa1b5a458f7d93a64df08ce139b7b3d2d087e349c854b89c4a3c2b71"};
        yield return new Stamp {Label="0.0.89", Exe="dd11985f1ddc7922751b4eb0ecc4ac0d9afc248c8c71f45a16a054aba40e1216"};
        yield return new Stamp {Label="0.0.90", Exe="5b353c47e383b4be251c9b332ab90e3082b195ef3b0d85b078e5ebb8cc60c22c"};
        yield return new Stamp {Label="0.0.91", Exe="d44f2832a651e1452adb0a0297ba39ed8175fd54d59badab718a9944d128ef6a"};
        yield return new Stamp {Label="0.0.92", Exe="d0d23a3cce7a76bc3be6b096b95c565b77d6d1a7642026bb6c9a1a6d07230ddd"};
        yield return new Stamp {Label="0.0.93", Exe="5d95806457e2fcf78d52c60fafc7367355ae124246fda6569a883f00b847fc8e"};
        yield return new Stamp {Label="0.0.94", Exe="1ba8c77ac8f624ff90773212a263a0e9f6c36b7c55d2aba81dc28fa5d023ae86", Id="4c02295f1acddffbfc9146c82bfb55996e13b27b1bb5a18960e1c141860842da"};
        yield return new Stamp {Label="0.0.95", Exe="348b93cbb42e5c861be63ddb65eda3e2825862c032f386ea69e59f4688782486", Id="3b9e42d0ef3407277ef5d341c0236ed17018a9ddf4d8d9e117c46bc48d211b29"};
        yield return new Stamp {Label="0.0.96", Exe="6797c4b1f0cb58952326865716f0feafc3cbfce5c7498327ccda219846b8f23c", Id="726c19047c599bd2b82ec46962c938d558f58e659ed86f45b293d3b99a9d6bc0"};
        yield return new Stamp {Label="0.0.97", Exe="28da2ce95663c594d907a2c8660b18492f5ffabb72ea47c07c55532b725a5736", Id="1e842f7ddfd9c17b31d6386dee6c407d24018eadc26782f8d3bf8e12c79de0e4"};
        yield return new Stamp {Label="0.0.98", Exe="7f804bc6d4e9a4fbd53247c95ba7073bfebcdf806db81ed4a1831a5266f4e218"};
        yield return new Stamp {Label="0.0.99", Exe="4cf8f0e4dc42e0444667097126ef79f022f0f3b0a77203d813c9f32141303587"};
        yield return new Stamp {Label="0.0.100", Exe="a41fb67fea45517cd9773d94d1e58300712bb0a496d24d22971882bc36382724"};
        yield return new Stamp {Label="0.0.101", Exe="3f86b8882dd5610ef25116aee43e88329de05f456b78580331444e84e59fd788"};
        yield return new Stamp {Label="0.0.102", Exe="0a465ed70f19552974cca578caaa24c1e7169005bdd08eb3b103ed298095d22d", Id="660633fd94261ecd50432aae36375e0df0665d2df50f0591a2ee37fb0012f73d"};
        yield return new Stamp {Label="0.0.103", Exe="fa3ba2bf751844d1af05b15b049ea6a172190060008608acf656dfc8538da363"};
        yield return new Stamp {Label="0.0.104", Exe="4ab24305258388cd95d59aa5092117cff0bbac23c91e4857d82a83bdfe7f6e91"};
        yield return new Stamp {Label="0.0.105", Exe="aa1d02790a0863b2c4ac0c7334885216be9c648b4ce52e4c8e59ad6e528bee6a"};
        yield return new Stamp {Label="0.0.106", Exe="7407f89269f1d7912295fb09c6c405234eff7f44732a5a897addea4a7d43f263"};
        yield return new Stamp {Label="0.0.107", Exe="c6a57ca781dfa7909874e8d6868361585de45bd1fdea329ec3bab05b7268f3f7", Id="fb76c5bbf57b5dfe1d41abc6768a23a940169aba393796c58fa45dfac49ca16e"};
        yield return new Stamp {Label="0.0.108", Exe="9ef7074d0664a85ab7e607c444eb7a635eac0687fb815eb97a46ec3401c7f177"};
        yield return new Stamp {Label="0.0.109", Exe="c3bc54dd317b73b1dad48fddf4d74a2115daba553947ca62daea486b16a5e85e"};
        yield return new Stamp {Label="0.0.110", Exe="edfdce7d5c9b21d89a335687c58c0c5149a4feb9ae4a92c8156f29a41b7cb896"};
        yield return new Stamp {Label="0.0.111", Exe="26e1e3b5b0c6d0d89b1016a7bcc59a5f06c6a4400adceb994129264f80ed1c50"};
        yield return new Stamp {Label="0.0.112", Exe="46a6f4d32e0708346332542504900a99c8fdd1009f33501aceeb79adefa7ea6a"};
        yield return new Stamp {Label="0.0.113", Exe="aaefb0cca621dd9222801022dfc3175fea17bde9fc857da85ca7306be3a6afd6", Id="e95e7ef5a76ee73514c14687468208fa1b21fd783f758a560df2f6f15cd3b6c8"};
        yield return new Stamp {Label="0.0.114", Exe="08e367533419f07520c7eb0e869c3d386db19926e855fdb20392aeeee28fc228", Id="cbe861e704dccdde0ecadbdb3e33e4fefafa6e2286aa367f2f3371f22cdda430"};
        yield return new Stamp {Label="0.0.115", Exe="855ef9598170dd34b7b0307b7c9308fb8fc9d9b69c8fe8389a59f1ec2c23c56b", Id="5b6ae823e8b9914a20a0cbbd384f97189c4517af880735ae42439ee06e2fc743"};
        yield return new Stamp {Label="0.0.116", Exe="4e2199580e56fccb09ea80bc18a7963da16295a1490185c3a7059e5130ed6eb1", Id="b6ff8ccc8d2411710d40a24d757cf904a9ea94312b7fd779964a75d0512b0f58"};
        yield return new Stamp {Label="0.0.117", Exe="7992a4d4c80b1a86f874b3952dfec62234884c9419d684d42ecd5137b93b1396"};
        yield return new Stamp {Label="0.0.118", Exe="8b07cd9915341cfb9d87f08d373ffc4b3cead066d2fc07cbdb8b0ce7501092dd"};
        yield return new Stamp {Label="0.0.119", Exe="5280a5f607eede16008c82f151998957fa5e20cde94d5d27e6248f4768641982", Id="d44132d3124bf192ec4cc71ee140e9bede80933c1ae6c70719ca18553bf39c19"};
        yield return new Stamp {Label="0.0.120", Exe="36eb7a3f3e59ba25caf9a39ff650c686c1269f609078bc863bd6377f55c062e4"};
        yield return new Stamp {Label="0.0.121", Exe="9fdcb09f7af3a91492055239b482b9f5437ae131a05e59e9577be815367bdfae"};
        yield return new Stamp {Label="0.0.122", Exe="78a5b724be4ce8dafd39f32476ad60463b04de7149acc0b05a489978c0d03b7e"};
        yield return new Stamp {Label="0.0.123", Exe="e553e2f490aa29156b7863803b511d0c94629a96a3e6b71ae780cf302b43a7a7"};
        yield return new Stamp {Label="0.0.124", Exe="742a48d2634f127ae64ff44d03d895e49e34ada43386545d77a9206f454365f3", Id="5ff9d275f12561e0e5333f4d34483cabd0fa973fd986c6a9450a83f5b0fd0609"};
        yield return new Stamp {Label="0.0.125", Exe="5a5a112c2760ffd65524ec5d1bfbc3e97ded2051909e2afa29bd286ea52e13fb", Id="4589838c7d4c96ebe1d6edd689e0de117874413fab00f97a51f59f2adeb6122c"};
        yield return new Stamp {Label="0.0.126", Exe="e169a98deedda48e98e4c97dda3e9f16492f07693869dd063654beea3a0e813a", Id="4dfcf48ae1e0fd0a9c1c25e12bb5326f0630bce81293e880e0d0a8291b1d14d5"};
        yield return new Stamp {Label="0.0.127", Exe="a138db7bca4889f9388f5533e423e442ba603e5622aabecf8709f28c425bd004"};
        yield return new Stamp {Label="0.0.128", Exe="afa44ca2be4630fe1c9f8585c3cf84ebf64ac5d12844d6488121ca2b4225a6f2"};
        yield return new Stamp {Label="0.1.29", Exe="92a6d5df7fcd1094b37a34dc6d560f7e47231e92e97dacce31444c129b4c982f", Id="a1d4fdd98f2476288dae9248d1d38646d1d21575c07659f0ad7defd1f9f712e5"};
        yield return new Stamp {Label="0.1.30", Exe="e16ffc3111281351ac33cb929b687da5bd917752d17181cdc7bf9a2fe20685d3", Id="feb8f102dade2c198881a8d71f632e1069ac89ca48c0ed9cc5decccd8618bfd7"};
        yield return new Stamp {Label="0.1.31", Exe="706ac543793aee84078f4540abc5ecc9f987467663e584e3b70fbd66173777f1", Id="607b9c9bd579c66feaa10afc91242d8b1e164b8bd15174f4ee88c4cc4ec62938"};
        yield return new Stamp {Label="0.1.32", Exe="1234f2e1e5e8a247650f0a13fb0b5347e0b31edfabc26499afc4bf6c07c35ade", Id="762ec79043f7a2422b2615c7af6a5d4c363a97c08c9a0669aaca9862a6916363"};
        yield return new Stamp {Label="0.1.33", Exe="ed015971927b72cf9863e6c94d83ce2df44534cb60df601fbfff5db54e052cca"};
        yield return new Stamp {Label="0.1.34", Exe="20120b53d1e8a70a8f87bae8c895821f82442b10dbb54c4778df87b83b9342fd", Id="0d117060f65fc819a9d0515f33c1bbf66ae6a01f69c118cfb7a19ed0729acd6f"};
        yield return new Stamp {Label="0.1.35", Exe="e890fee74a4bfe369c4ab54f53e7285c6d5c04cad8d7fa1993d61ef3621bf845"};
        yield return new Stamp {Label="0.1.36", Exe="81e10276624a4b736e492d96b80ff1ee36bef2bc57e44a9827ba6f8da63b487d"};
        yield return new Stamp {Label="0.1.37", Exe="acbeca96d68990902fc6f8e4164eeb8d35300591140e3cbb20833146957fdd76"};
        yield return new Stamp {Label="0.1.38", Exe="86511305da0d966986b049f20f998dd79e017a17ba1842929ed90465ebe39498", Id="f0b1255b37bf3925001e4972ff69054c4e40af9ad1445d496082f439ab0d55e4"};
        yield return new Stamp {Label="0.1.39", Exe="117b4e1d08bbf347dc33b5825ef457f402b33d95a65df94a893693d537370702"};
        yield return new Stamp {Label="0.1.40", Exe="172a819f571ec82cf4f575e570a0ad92fa7d9e145c6e4beabc1914ded61b8e91"};
        yield return new Stamp {Label="0.1.41", Exe="081909f8eaefec835bc3b82f6671b4a57be5ef8de67f4930b1d1e8b56eeeaeee"};
        yield return new Stamp {Label="0.1.42", Exe="e97cbe345d3ff8bcd4056fd8397c074b99755ea0144ec14f0abd8094dcd3f6d7"};
        yield return new Stamp {Label="0.1.43", Exe="8ccde826c888d15b2ee55ffb1ebabaca7d34d3c72ea0d1fbaef2a844e63584cc", Id="4df5a26bbc67872fc702c4993854074fc95283c0191d7c24bfd4100632b89f4d"};
        yield return new Stamp {Label="0.1.44", Exe="2339c10a2b6a61f96ee1c2b1452933f39442554a585a5991df326809df7e1502"};
        yield return new Stamp {Label="0.1.45", Exe="194aa2abc6112d50d3e6f451974767d83809f70ff7be5a8145eaca00f3d073ca"};
        yield return new Stamp {Label="0.1.46", Exe="2ca036bfc7b6cee1eb9cbf9326f86e63b7009e63cd55581afb009c51515361f8", Id="48aedbc8319c63600512aae5cdf7500a03c14c3267332bf2eef4be6ae3e8b91d"};
        yield return new Stamp {Label="0.1.47", Exe="db9df8f9482775bc8883d55d603529247ce00e98a326dbef99b7f25179752244", Id="64b937e6b4a5747fab8c1eefa2074e4738d621b751c12cc6f619e1652748dcbd"};
        yield return new Stamp {Label="0.1.48", Exe="9c441ed88a00188649518c6554d11fe060890e093b36849d564fdb98299aeb9a", Id="dcfe82c8175557d291c5c4182c6b5045e16f8a3d7e02934d3da979f72cbcc1ad"};
        yield return new Stamp {Label="0.1.49", Exe="1a918d72d5e576ef4f5d5643532a981e1baa03e66bdcb477b1c1dc0b9fb2a16b", Id="d0ddeb2f837c63c54dbbaf287a2120f5c3a1149607a329cea44cc6c410736dae"};
        yield return new Stamp {Label="0.1.50", Exe="b80d9ad8efb1d370348b8822131cff04803bd84defd584bd2d3853e5d360cf15", Id="4e3dfe5103db2a9962818ceaccf85ce2be5dbf2d5026c480cdebc9cf50c22897"};
        yield return new Stamp {Label="0.1.51", Exe="412bec89ca25f135aba4ea444d08ee59f6ff44a0082b2960eb7829592387aac0", Id="ffb2d26898b8df231e782a079fe919b659d9881595696f58547d6a9b32e212f8"};
        yield return new Stamp {Label="0.1.52", Exe="0744bcd9218a450a39656511a71e3742c77422f6448677e2329e3c2c24b451a7"};
        yield return new Stamp {Label="0.1.53", Exe="71c3ac3494e1a4f4c7fb7170625bbc0b2b65cd24bfbd3d0be9a15d2e5e878443", Id="3d9eca8ee4414e6a7ae83ffd095bb53339358d56129e05fef1e2a7b405e1ca30"};
        yield return new Stamp {Label="0.1.54", Exe="f65b61a24250cdad5ba6fad666d0f13fcf94bc16b379b136575ec11878570555", Id="ef76920424f8b417754ea53fac6b1eb43c565366c52bd0d86526c2262dc84d6d"};
        yield return new Stamp {Label="0.1.55", Exe="12e091872861b189c101cb352bb8ec9bc8c79c453284f43400ba1dec52bd59e8", Id="7a5003303c950da5914b748c383d9b13009aef18353962179f200a4b7f5bf0d1"};
        yield return new Stamp {Label="0.1.56", Exe="d66988e5e67b7da61d346981db8a0330d19cd666d1abfb24fded0b89ed92ff06", Id="5c7bcb413ac2b35ce6643554f0f85efeb0ccfabb3331cbca81f70a3d54bfa527"};
        yield return new Stamp {Label="0.1.57", Exe="6e1751339fa6b31f6ab7afc16bd2eab4e9aa8119f30e4041f49a81ae4c8fe12e", Id="24f33e955b0b52158e95b32db9dae9ec96664fa39008b34a9eb5693b12ab4460"};
        yield return new Stamp {Label="0.1.58", Exe="409428a871f1000623e6ed71f3233aabfdbff37ef85a34182a1290c56a977825", Id="a0aab6179c10c66f52da56d484647ba880afbe191e8e71f3043bbd1be4ec0840", Manifest="f19df5d59859f62c60d14e27b69c3ad8be5266fc4bec90bdb9fd10c4c4a81046"};
        yield return new Stamp {Label="0.1.59", Exe="276c7640e863949a4a08c23487a5eefe1b616b69355ff384f43d8e62440faa87", Id="5d604f4424a1f568d7faf1d9a6464bbc4a9b4f1ed58499b9aa1f2661ed41f676", Manifest="1fbe069b8ea8b9896fb26a5c567753bc13394d08ae29ead5cc3428023549760b"};
        yield return new Stamp {Label="0.1.60", Exe="e7e4dbdb0c985573015eb0dd2431166429c3e413beefbb6ea6c7a27313e67e93", Id="0e3ef1364464a681f4aeaca511d7767d578a4b063df0163cbd8288290ebf4b25", Manifest="6d5a54181c0947d335b4228ae9ee283ca9b62d6975f6371de4c592573fec4450"};
        yield return new Stamp {Label="0.1.61", Exe="a47078c247b3ca8fc0aeca03351f817074d680d673ce524cc78ac631096b33fe", Id="cf6b254b2c2141a4b76b624482b59930c1728fe4f4902c512688ff11447db0b1", Manifest="230daad09824a11ea900bb44edfe63d3dd5b15c029847839209c67a4f45fd545"};
        yield return new Stamp {Label="0.1.62", Exe="e0a189d3da9e85614a791de16c5175ff14c589814ed7846b98c3e7215b6d6ad5", Link="fe6cc75d1d90ef9638cf6b37620543ee8480e919df1330975981f30ab493f14f", Id="682ba371e4253987442f7c8c8c8c1c7346cd6b42168f8f2bdd2eef09f8e1e60a"};
        yield return new Stamp {Label="0.1.63", Exe="de06704a4d4926945947a7e08375ad9ad9b0362482bf4bcac20ae4c386da0c01", Link="53f0fd7629720bc8b6015f27664daa034511c9a5eb30d67f98be32a84e131ff8", Id="7191a4a00b79682abe0fd282b41d26b77f07ad1b5d61502462e2da0f732fbbc2"};
        yield return new Stamp {Label="0.1.64", Exe="dde57ee57cdebcc83af94d9c4b1faf3a038e1fa91f696a65c99987c5962414f8", Link="fd03226b2b0a38b54b6fadce6cf58ef76fc397810c9802b28ffb87b98ef91641", Id="a86a9339b5bd550c7d35f1fcd5ba77830f545400affba532272c41ad0d0bd0ee"};
        yield return new Stamp {Label="0.1.65", Exe="754f384ec2b7371d107cebca13af582b9f5e5f3c7e7e7cbc7a8a2d45cf98e6c9", Link="64132cf5a036b0ef50a450e8930039b812b5dc35eb0133145bfcb393b6bcbbf2", Id="dfa28cd3c3cd2f423df06e86e7e66c3737b9aa347a18f9ef3a02ff7b9feb357e", Manifest="427502c038044643bcd8b21a497592efee64d983e28f71da5c56f735c4109845"};
        yield return new Stamp {Label="0.1.66", Exe="a7bc1ebf58bb9639d6d4a63dede5e9ed04d97b58eaed6f9507a73f5fd2f90614", Link="a9cb99a64deb812abf21cdd20e2ce6b727826a68f325d9fe9083789adabd0164", Id="0c8348337548bfc526aba803a0080f673e3ba27514b2f06967474eb18cd834ba", Manifest="fdf128b6c57e6b5d9f568f6b15a83d750ff62ec9ffbbdbc5814fd3f3f37cd7dd"};
        yield return new Stamp {Label="0.1.67", Exe="3c43cd97472bb16ef8ac351659f9586ebcc8bd6bc5532a1b3f9138893f0aaa33", Link="783429c047cf493a678afdccd02c0a050134ff346d85702b8fd1815fae01372c", Id="255ac90f3e9830f665f3ff54d84c3d984cf5c49af4fc376444cfd92fcca5b4a3", Manifest="3e1076cce3c7eec504042e7bea3360185a90ebb1c852ee4443e58debfda47a93"};
        yield return new Stamp {Label="0.1.68", Exe="8f77ad01780b6cf17bd97fad2b4b342ce742c2382422e8324efe5ec4a06fbb1b", Link="f3cecd4b5a3109009d309205ae74d00d0fb560abaffcf722fea2e2dc2320f272", Id="fadabc72c87e4523e6582f5e6a9351590c732b2d83999dea19ac00e7e2f4d437", Manifest="fd32aa59da1d169c398eca421d4c7a36e19b3f7f742bb72f83d2cbf23ddb7076"};
        yield return new Stamp {Label="0.1.69", Exe="8b12d88e95b53f344f39b1ae34c67fac3cdce394878fbf316e948208097c1bc2", Link="510eedefb7803d4fa72313c44f81d310e31da1aa5a6e1d31281015b67bf7e764", Id="ab8e861a21d23e4a054e738a77c67c48aff39f2842c2752bffbf4245f6e7bbdb", Manifest="b839cc013c48131557dd037966d86c8ec7d8e91543ef79e94b7d831f0d715f03"};
        yield return new Stamp {Label="0.1.70", Exe="8d6f98fe0be4b4c81371dfaa2adfdaaeb82f45d63add11578f8079127c3a2267", Link="376246fbb2764d818b91e62b11fb27c3dfe444cd250b3cd3beb7996608c4fb64", Id="a8b587d236b228686418af2843a4470c0e157ced0e0ba5dfad69d9c763d25df7", Manifest="8cbb510e23fd07f36d34791b1bd3d2adf26142a17b7efb3af13581ccd158c4f0"};
        yield return new Stamp {Label="0.1.71", Exe="2c62e8da14632acbfefb9adaf1d366b2a27d637539196c7534e9ed82aeab5b5b", Link="b34eed1399f2824ddc4948339bf42896bd1192d5e24bb480f9ea52107ea52f80", Id="7571774c4a058ad7d1c300daf3ae9450d52fb0a098110ed20c1206943a039898", Manifest="00bc15f659a303ec178e94d02f0a7ceb1ed2bbc45d0061381174b58269d48708"};
        yield return new Stamp {Label="0.1.72", Exe="2c0594f3bdc508602db594e55284278f9b160a4eea9d38d4e2d93d39dabf13f1", Link="28e09bbcab441a22dd0cce16aada7b0ae797993302e66fa34f05c065f920a616", Id="325abbeb1273f00d3e5ee63a23ff032d8198fd3f3b09f4b8fb5e330284ff554c", Manifest="00bc15f659a303ec178e94d02f0a7ceb1ed2bbc45d0061381174b58269d48708"};
        yield return new Stamp {Label="0.1.73", Exe="6defe3e3313e07d509b7708ce090338d8103a97548df142ddbb332fc58f672bf", Link="452fd247a3d979a28a588f39aac32283440a767d1d0d33186c44828adbb529ae", Id="82e5418f131a383171e6aea53a600d2d4fc0d41e54d9aafe81fb80d222eb560d", Manifest="0ca966c6f81dee26f4a75317741db5debe56d66eb2711bf4188303774057e02a"};
        yield return new Stamp {Label="0.1.74", Exe="bba4e456599cd29c4ac0b2036cad3464e26cd291fa10c0cd92b41130286208d0", Link="02be8c38526b7eacfb5e593e19153d3724dd03d6e8c76684ab679ec71f0a708c", Id="17bdcac85b13635f5b7655cbac5cc286a44898eaac1215a09d57c0e4242b68c4", Manifest="2985218242f0198998d60cf2dcace73e0c50c3ec17ca49520c845f8b27241924"};
        yield return new Stamp {Label="0.1.75", Exe="b35abb75f3516e5bcdd709c09759fe91e7d3fa242079fba2db00c8b17395d264", Id="9c5f5326ccd9d70f802be9acc6889096a0bc129ae907675ded16286c391bfde5"};
        yield return new Stamp {Label="0.1.76", Exe="7b446c3c68132645cd35ccc2380f25a4453bc5a2ae8714b6e85c762de71ff2c7", Link="1bf9195e2fba84721f3dafe9dd5ccaa137288c42d5bfd1be814c64849adeb079", Id="268fc77f93c023e7f0a34fa2e9a91bd5af9f73bb98432d7f05dc0e1aa257b2f8", Manifest="2985218242f0198998d60cf2dcace73e0c50c3ec17ca49520c845f8b27241924"};
        yield return new Stamp {Label="0.1.77", Exe="1d78fbf3f9e979467ec853dae13584eb77120f2d666e29b031891a44b982a2b4", Link="5126c4758447f73bf2f423c483fef2fd4a855302c1597a26ba4631723e7530d5", Id="88d57143f065d2ab028b02942af9973fe7a863fef546e63e253eec6c36d42460", Manifest="c517b11f5ad0cf58762fd552de20f056d51874f16634a49bb8b564d243340000"};
        yield return new Stamp {Label="0.1.78", Exe="a55920af14ee1e0a4769ebea0b714ae77e7c67c685a1a2a3c80480126dfacb0c", Link="34c349ccfcf868d3099b6eebeaffb32ad75def52743e08782559e7de18d939c6", Id="fc44f060ee3c9b433c77ada39fb59bfa3e37bedfc5f70b6a3f3779e5673b734f", Manifest="c517b11f5ad0cf58762fd552de20f056d51874f16634a49bb8b564d243340000"};
        yield return new Stamp {Label="0.1.79", Exe="8cc4ac61162beca584094f5229c876b2bfa62f27be19af43863da87bd8262664", Id="3cdb81a337ac99d8e842d077525efbff5fcdcc1f50578897a4b1c3bac8161912"};
        yield return new Stamp {Label="0.1.80", Exe="1207e0358afd16faeb8665c489287dcb5cba4b51e5fa50cf558bee0e59adb1a3", Link="3b2ad41131d4a34d013b30fcfef09a21e871f19c0a386b4972d710c8a4a2d670", Id="065f7a5bf13660b8c66545098c0519ccb0b9093aa3b4db39d5bf26b0991f95d2"};
        yield return new Stamp {Label="0.1.81", Exe="0d5900734d5830213685fbdb031caff60dee1a2969d19d54701cd210f3238f6a", Link="dbcabe690c49a30aa7d22af5d093df87cb26a0b5c0f0555ecafe332d21965e72", Id="232d6b01d48875b581e26e4e3a40401fd685f313a60a2425d0d5a317db9f0830", Manifest="2af8524f18aa6d7ec6d545d5e46f21d184bb677582d30298674acc4273d73217"};
        yield return new Stamp {Label="0.1.82", Exe="f4888dbf1d8683efdb1a2c799aa04a0aef3421fb5f7f8b077de585f84e14d4b4", Link="c3e44582ff467ce1f8b370d7ede1752a65b2ad116b3226aed0e18ea658b40be8", Id="71a9facabacd537139749a6ed0587dba1f20706ced27cd1a5da081ce75f8c6bc", Manifest="2af8524f18aa6d7ec6d545d5e46f21d184bb677582d30298674acc4273d73217"};
        yield return new Stamp {Label="0.1.83", Exe="697d100dd4520c98c0ae518da1f9a3958c497ccd86fbf9da388a8f2a9dc3f0a5", Link="bb0d4923aa993d2f36029752fd67eaa799ac2e95d89cf80da294516147106968", Id="f91fca90be8848da5b19cf7d36cac5b3362b06abf620a37d9c72cab4dd45e2f7", Manifest="8348ac2231ea5a8854c0767d14ef7643faf2ac9a743c0494d1df6a7d3472120e"};
        yield return new Stamp {Label="0.1.84", Exe="a834365f38507fa8349633d09ac3723118cec712ccd888f8adf54e1676d86961", Link="8e481058dc054f109b39345f55b8621b9e20eeb8c040faf6cdbecbf028c1b1c4", Id="38cee1a0e802c8380a604dce28235265da1eb27eb13396405d84a4c6a3cb751b", Manifest="041039a031abebc06bf8c747af8d3019272ceb407eada806855dee076e0704bd"};
        yield return new Stamp {Label="0.1.85", Exe="2d2869bd070ea22ed1e9216b184f2313192bcb3a37c5114190cc5e9be4ce66a9", Link="b6bc2d52f8fd548bc83e014e3b4ac5683c465a0bec12d242f19c932fd19d9d4b", Id="a0a4b4e595a848967ee02b1c7a196cac08dedbb2ae96a086727c4026118b7222"};
    }
    static Stamp UninstallHistory(string label) {
        var full=Historical(label);
        if (full!=null) return full;
        foreach(var item in EarlyReleaseStamps()) if(item.Label==label) return item;
        return null;
    }
    static void VerifyPackageStreams(string file) {
        // The shell normally adds a Zone.Identifier to downloads. Other named
        // streams may contain personal content and are never removed.
        StreamInfo st;
        IntPtr list=FindFirstStreamW(file,0,out st,0);
        Require(list!=new IntPtr(-1));
        try {
            Require(st.name=="::$DATA");
            if(FindNextStreamW(list,out st)) {
                Require(Names.Equals(st.name,":Zone.Identifier:$DATA") && st.size<=65536);
                Require(!FindNextStreamW(list,out st));
            }
            Require(Marshal.GetLastWin32Error()==38);
        } finally { FindClose(list); }
    }
    static bool RemoveInboxCopies(string folder,HashSet<string> hashes) {
        if (String.IsNullOrWhiteSpace(folder)) return false;
        // Exists can also return false when a folder is inaccessible. Only
        // confirmed absence counts as done. Other errors reach the per-root catch.
        if (!Directory.Exists(folder)) return !Present(folder);
        bool done=true;
        using(var plan=new Plan()) {
            plan.Pin(folder,false);
            foreach(string path in Directory.GetFiles(folder,"*.exe",SearchOption.TopDirectoryOnly)) {
                if (!DownloadName.IsMatch(Path.GetFileName(path))) continue;
                try {
                    Protect(path);
                    // An exclusive handle keeps the exact bytes we verified
                    // attached to the deletion, including on browser duplicates.
                    using(var h=CreateFile(path,ReadData|Remove,0,IntPtr.Zero,3,OpenFlags,IntPtr.Zero)) {
                        Require(!h.IsInvalid);
                        Ordinary(h,false);
                        VerifyPackageStreams(path);
                        using(var stream=new FileStream(h,FileAccess.Read)) {
                            Require(stream.Length>0 && stream.Length<=1024L*1024*1024);
                            Require(hashes.Contains(Digest(stream)));
                            Ordinary(h,false);
                            int yes=1;
                            Require(SetFileInformationByHandle(h,4,ref yes,4));
                        }
                    }
                } catch(Exception) { done=false; }
            }
        }
        return done;
    }
    static bool RemoveDownloadedPackages(Stamp current) {
        bool done=true;
        var hashes=new HashSet<string>(StringComparer.Ordinal) {current.Exe};
        foreach(var record in EarlyReleaseStamps()) hashes.Add(record.Exe);
        Version version=Label(current.Label);
        for(int i=0;i<=9999 && i<(long)version.Minor*100+version.Build;i++) {
            Stamp stamp=Historical(new Version(0,i/100,i%100).ToString());
            if(stamp!=null && IsHash(stamp.Exe)) hashes.Add(stamp.Exe);
        }
        var roots=new HashSet<string>(Names);
        try { roots.Add(DownloadsFolder()); } catch(Exception) {done=false;}
        try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); } catch(Exception) {done=false;}
        foreach(string folder in roots) {
            try { if(!RemoveInboxCopies(folder,hashes)) done=false; } catch(Exception) {done=false;}
        }
        return done;
    }
}
