using SDRSharp.Radio;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SDRSharp
{
	public partial class MainForm
	{
		// 收藏电台落盘位置：程序目录下的中文文件夹，整个程序目录搬走它跟着走。
		// 文件夹路径可以在 SDRSharp.exe.Config 里用 A11y.FavoriteFolder 整条换掉。
		private const string FavoriteFolderSettingKey = "A11y.FavoriteFolder";
		private const string FavoriteFolderName = "收藏电台";
		private const string FavoriteFileName = "收藏电台.txt";

		// 启动阶段读收藏时 announcer 还没建好，问题先攒着，等构造函数末尾再播。
		private string _storageWarning;

		// 读收藏抛异常时置真：内存里只剩一个空列表，任何写回都会把用户原有的收藏整份抹掉。
		// 置真之后本次会话不再写收藏文件——代价是「这次改动没保存」，比「全都没了」小得多。
		private bool _favoritesLoadFailed;

		// 「不会保存」这句话每次会话只念一遍，避免每次增删收藏都重复。
		private bool _favoritesSaveSkippedAnnounced;

		private static string ProgramFolder
		{
			get { return AppDomain.CurrentDomain.BaseDirectory; }
		}

		private string ResolveFavoriteFolder()
		{
			string configured = Utils.GetStringSetting(MainForm.FavoriteFolderSettingKey, string.Empty);
			if (!string.IsNullOrEmpty(configured))
			{
				return configured;
			}
			return Path.Combine(MainForm.ProgramFolder, MainForm.FavoriteFolderName);
		}

		private string ResolveFavoriteFile()
		{
			return Path.Combine(this.ResolveFavoriteFolder(), MainForm.FavoriteFileName);
		}

		/// <summary>
		/// 读收藏：有文件就读文件；还没有文件时把旧配置里那一长串迁过来。
		/// 迁移成功后清掉旧键，从此只有文件一份——同一份收藏存两处，
		/// 迟早会出现"改了这边那边还是老的"。
		/// 迁移失败时按旧配置继续用，键不清空，下次启动再试，不丢数据。
		/// </summary>
		private string ReadFavoriteStationsText()
		{
			string file = this.ResolveFavoriteFile();
			try
			{
				if (File.Exists(file))
				{
					// 允许别的程序同时打开：用户很可能正拿着记事本看这个文件，
					// 这时用默认共享方式读会直接失败，收藏会莫名其妙变空。
					string text;
					using (FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
					using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
					{
						text = reader.ReadToEnd();
					}
					if (text.IndexOf(',') >= 0)
					{
						// 1.6.2 之前写成了一行多条，顺手按一行一条重排。
						// 写不进去（只读目录、被别人占着）也不影响本次使用，读的时候本来就兼容逗号。
						this.WriteFavoriteStationsText(text);
					}
					return text;
				}
			}
			catch (Exception ex)
			{
				this._favoritesLoadFailed = true;
				this.NoteStorageWarning("读不出收藏电台文件，本次按空列表处理，改动不会写回", ex);
				return string.Empty;
			}
			string legacy = Utils.GetStringSetting(MainForm.FavoriteStationsSettingKey, string.Empty);
			if (string.IsNullOrEmpty(legacy))
			{
				return string.Empty;
			}
			string migrated = legacy.Replace(',', '\n');
			if (!this.WriteFavoriteStationsText(migrated))
			{
				return migrated;
			}
			try
			{
				Utils.SaveSetting(MainForm.FavoriteStationsSettingKey, string.Empty);
			}
			catch (Exception ex)
			{
				this.NoteStorageWarning("收藏已迁到文件，但旧配置没清掉", ex);
			}
			return migrated;
		}

		/// <summary>
		/// 写收藏：一行一个，先写 .tmp 再替换，避免断电或崩溃留下半截文件。
		/// 返回 false 表示没写进去，由调用方决定怎么说，绝不假装保存成功。
		/// </summary>
		private bool WriteFavoriteStationsText(string text)
		{
			string file = this.ResolveFavoriteFile();
			string temp = file + ".tmp";
			try
			{
				string folder = Path.GetDirectoryName(file);
				if (!string.IsNullOrEmpty(folder))
				{
					Directory.CreateDirectory(folder);
				}
				StringBuilder builder = new StringBuilder();
				builder.Append("# SDR# 收藏电台\r\n");
				builder.Append("# 每行一个收藏，格式是 频率:解调模式:设置快照:台名，最后的台名可以省略，程序会自动重写本文件。\r\n");
				builder.Append("# 以 # 开头的行是注释；手改时只改数值部分，别动冒号。\r\n");
				string[] lines = text.Split(new char[] { '\r', '\n' });
				for (int i = 0; i < lines.Length; i++)
				{
					string line = lines[i].Trim();
					if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
					{
						continue;
					}
					// 旧版本保存时用逗号把多条挤在一行，用户手改也可能这样；
					// 条目本身只用冒号和竖线，不含逗号，所以这里拆是安全的。
					string[] entries = line.Split(',');
					for (int j = 0; j < entries.Length; j++)
					{
						string entry = entries[j].Trim();
						if (entry.Length == 0)
						{
							continue;
						}
						builder.Append(entry).Append("\r\n");
					}
				}
				File.WriteAllText(temp, builder.ToString(), new UTF8Encoding(false));
				if (File.Exists(file))
				{
					try
					{
						File.Replace(temp, file, null);
					}
					catch (Exception)
					{
						// 有些文件系统不支持替换，退化成覆盖；已经有 .tmp 完整内容，覆盖也是全量。
						File.Copy(temp, file, true);
						File.Delete(temp);
					}
				}
				else
				{
					File.Move(temp, file);
				}
				return true;
			}
			catch (Exception ex)
			{
				try
				{
					if (File.Exists(temp))
					{
						File.Delete(temp);
					}
				}
				catch (Exception)
				{
				}
				this.NoteStorageWarning("收藏电台保存失败", ex);
				return false;
			}
		}

		/// <summary>
		/// 把读回来的文本拆成一条条收藏。兼容两种写法：
		/// 一行一条（现在写入的格式），或整段用逗号连着（旧配置的格式）。
		/// 以 # 开头的注释行整行丢掉——注释里可能带逗号和冒号，不能参与拆分。
		/// </summary>
		private static string[] SplitFavoriteEntries(string text)
		{
			List<string> entries = new List<string>();
			string[] lines = text.Split(new char[] { '\r', '\n' });
			for (int i = 0; i < lines.Length; i++)
			{
				string line = lines[i].Trim();
				if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
				{
					continue;
				}
				string[] parts = line.Split(',');
				for (int j = 0; j < parts.Length; j++)
				{
					string entry = parts[j].Trim();
					if (entry.Length > 0)
					{
						entries.Add(entry);
					}
				}
			}
			return entries.ToArray();
		}

		private void NoteStorageWarning(string what, Exception ex)
		{
			this._storageWarning = what + "：" + ex.GetType().Name + "，" + ex.Message;
		}

		/// <summary>
		/// 启动阶段的存储问题在这里补播一次。放在构造函数末尾，
		/// 是因为此时 announcer 和争渡通道都已经就绪。
		/// </summary>
		private void NotifyStorageWarnings()
		{
			if (string.IsNullOrEmpty(this._storageWarning) || this._accessibilityAnnouncer == null)
			{
				return;
			}
			string text = this._storageWarning;
			this._storageWarning = null;
			this._accessibilityAnnouncer.Diag("STORAGE warning " + text);
			this._accessibilityAnnouncer.Announce(text + "，收藏文件在程序目录的收藏电台文件夹里", false);
		}

		/// <summary>
		/// 同名文件已存在时改用「-2」「-3」……，绝不覆盖。
		/// 导出与快照的文件名只到秒，而按住快捷键时系统每 30 毫秒补发一次按键：
		/// 同一秒里按两下，第二下会把前一份直接盖掉，而前一份已经念过「已保存」。
		/// </summary>
		private static string MakeUniqueFilePath(string path)
		{
			if (!File.Exists(path))
			{
				return path;
			}
			string directory = Path.GetDirectoryName(path);
			string name = Path.GetFileNameWithoutExtension(path);
			string extension = Path.GetExtension(path);
			for (int i = 2; i < 1000; i++)
			{
				string candidate = Path.Combine(directory,
					name + "-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + extension);
				if (!File.Exists(candidate))
				{
					return candidate;
				}
			}
			return path;
		}
	}
}
