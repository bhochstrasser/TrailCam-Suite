using System.IO;
using System.Windows;
using TrailCam.Shared;
namespace TrailCam.UI;

public static class MigrationPrompt
{
    public static void Offer(AppKind kind,SettingsStore store)
    {
        try
        {
            if(Directory.Exists(Path.GetDirectoryName(store.PathName)))return;
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var sources=UserDataMigration.Sources(kind,local);
            if(sources.Length==0)return;
            string name=kind==AppKind.Editor?"TrailCam Editor":"TrailCam Organizer";
            if(MessageBox.Show("Copy compatible settings and history from earlier installations?\n\n"+string.Join("\n",sources)+"\n\nOriginal files are retained. Choose No to start fresh. Legacy registry preferences are not imported.",name+" — migrate existing data",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                UserDataMigration.Copy(kind,store,sources,AppContext.BaseDirectory);
            else store.Save(new AppSettings());
        }
        catch(Exception ex){MessageBox.Show("Migration could not be completed. Original data was not changed.\n"+ex.Message,"TrailCam Suite",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
}
