using System;
using System.Diagnostics;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using LibVLCSharp.Shared;
using Microsoft.Win32;
using Newtonsoft.Json;
using NodaTime;
using player.Auth;
using player.Modula;
using player.Properties;

namespace player
{
	// Token: 0x02000012 RID: 18
	internal static class Program
	{
		// Token: 0x060000D9 RID: 217
		[DllImport("dwmapi.dll", PreserveSig = false)]
		public static extern bool DwmIsCompositionEnabled();

		// Token: 0x060000DA RID: 218 RVA: 0x000105B8 File Offset: 0x0000E7B8
		public static string convert_Subtitle_to_string(Subtitle su)
		{
			string text = JsonConvert.SerializeObject(su);
			return text.ToString();
		}

		// Token: 0x060000DC RID: 220 RVA: 0x00010644 File Offset: 0x0000E844
		public static Subtitle Process_Sub(string su_json)
		{
			bool flag = su_json != "";
			Subtitle subtitle2;
			if (flag)
			{
				Subtitle subtitle = JsonConvert.DeserializeObject<Subtitle>(su_json);
				subtitle2 = subtitle;
			}
			else
			{
				subtitle2 = new Subtitle();
			}
			return subtitle2;
		}

		// Token: 0x060000DD RID: 221 RVA: 0x00010678 File Offset: 0x0000E878
		public static int random_position_sub()
		{
			Random random = new Random();
			return random.Next(0, 9);
		}

		// Token: 0x060000DE RID: 222 RVA: 0x0001069C File Offset: 0x0000E89C
		public static void show_subtitle(string su_json, MediaPlayer _mp)
		{
			Program.duration_show_s = 0;
			Program.interval_show_s = 0;
			Program.position_random_sub = false;
			_mp.SetMarqueeInt(VideoMarqueeOption.Enable, 0);
			Subtitle subtitle = Program.Process_Sub(su_json);
			bool flag = su_json != "";
			if (flag)
			{
				bool flag2 = subtitle.status == "1";
				if (flag2)
				{
					bool flag3 = subtitle.type == "1";
					if (flag3)
					{
						_mp.SetMarqueeInt(VideoMarqueeOption.Enable, 1);
						Program.duration_show_s = 0;
						Program.interval_show_s = 0;
					}
					else
					{
						bool flag4 = subtitle.type == "2";
						if (flag4)
						{
							bool flag5 = subtitle.duration_show_s != 0 && subtitle.interval_show_s != 0;
							if (flag5)
							{
								Program.duration_show_s = subtitle.duration_show_s;
								Program.interval_show_s = subtitle.interval_show_s;
								_mp.SetMarqueeInt(VideoMarqueeOption.Enable, 0);
							}
						}
					}
					_mp.SetMarqueeInt(VideoMarqueeOption.Size, (int)short.Parse(subtitle.font_size));
					_mp.SetMarqueeInt(VideoMarqueeOption.Opacity, (int)short.Parse(subtitle.Opacity));
					bool flag6 = subtitle.position_type == "11";
					if (flag6)
					{
						_mp.SetMarqueeInt(VideoMarqueeOption.Position, (int)short.Parse("0"));
					}
					else
					{
						bool flag7 = subtitle.position_type == "12";
						if (flag7)
						{
							_mp.SetMarqueeInt(VideoMarqueeOption.Position, (int)short.Parse("10"));
						}
						else
						{
							bool flag8 = subtitle.position_type != "10";
							if (flag8)
							{
								_mp.SetMarqueeInt(VideoMarqueeOption.Position, (int)short.Parse(subtitle.position_type));
							}
							else
							{
								Program.position_random_sub = true;
								_mp.SetMarqueeInt(VideoMarqueeOption.Position, 9);
							}
						}
					}
					_mp.SetMarqueeInt(VideoMarqueeOption.X, (int)short.Parse(subtitle.margin_X));
					_mp.SetMarqueeInt(VideoMarqueeOption.Y, (int)short.Parse(subtitle.margin_y));
					_mp.SetMarqueeString(VideoMarqueeOption.Text, subtitle.txt);
					string txt_color = subtitle.txt_color;
					string text = txt_color;
					uint num = <PrivateImplementationDetails>.ComputeStringHash(text);
					if (num <= 1618317229U)
					{
						if (num <= 327924046U)
						{
							if (num != 151353621U)
							{
								if (num != 315452821U)
								{
									if (num == 327924046U)
									{
										if (text == "0xC0C0C0")
										{
											_mp.SetMarqueeInt(VideoMarqueeOption.Color, 12632256);
										}
									}
								}
								else if (text == "0x000080")
								{
									_mp.SetMarqueeInt(VideoMarqueeOption.Color, 128);
								}
							}
							else if (text == "0x800000")
							{
								_mp.SetMarqueeInt(VideoMarqueeOption.Color, 8388608);
							}
						}
						else if (num <= 657591885U)
						{
							if (num != 600072221U)
							{
								if (num == 657591885U)
								{
									if (text == "0xFF00FF")
									{
										_mp.SetMarqueeInt(VideoMarqueeOption.Color, 16711935);
									}
								}
							}
							else if (text == "0x808000")
							{
								_mp.SetMarqueeInt(VideoMarqueeOption.Color, 8421376);
							}
						}
						else if (num != 1241223149U)
						{
							if (num == 1618317229U)
							{
								if (text == "0xFFFFFF")
								{
									_mp.SetMarqueeInt(VideoMarqueeOption.Color, 16777215);
								}
							}
						}
						else if (text == "0x00FF00")
						{
							_mp.SetMarqueeInt(VideoMarqueeOption.Color, 65280);
						}
					}
					else if (num <= 2363204909U)
					{
						if (num <= 2048259589U)
						{
							if (num != 1985159181U)
							{
								if (num == 2048259589U)
								{
									if (text == "0x008000")
									{
										_mp.SetMarqueeInt(VideoMarqueeOption.Color, 32768);
									}
								}
							}
							else if (text == "0xFFFF00")
							{
								_mp.SetMarqueeInt(VideoMarqueeOption.Color, 16776960);
							}
						}
						else if (num != 2315421565U)
						{
							if (num == 2363204909U)
							{
								if (text == "0x0000FF")
								{
									_mp.SetMarqueeInt(VideoMarqueeOption.Color, 255);
								}
							}
						}
						else if (text == "0x008080")
						{
							_mp.SetMarqueeInt(VideoMarqueeOption.Color, 32896);
						}
					}
					else if (num <= 2730046861U)
					{
						if (num != 2480445477U)
						{
							if (num == 2730046861U)
							{
								if (text == "0x000000")
								{
									_mp.SetMarqueeInt(VideoMarqueeOption.Color, 0);
								}
							}
						}
						else if (text == "0x808080")
						{
							_mp.SetMarqueeInt(VideoMarqueeOption.Color, 8421504);
						}
					}
					else if (num != 4085238285U)
					{
						if (num == 4235290925U)
						{
							if (text == "0xFF0000")
							{
								_mp.SetMarqueeInt(VideoMarqueeOption.Color, 16711680);
							}
						}
					}
					else if (text == "0x00FFFF")
					{
						_mp.SetMarqueeInt(VideoMarqueeOption.Color, 65535);
					}
				}
			}
			else
			{
				_mp.SetMarqueeInt(VideoMarqueeOption.Enable, 0);
			}
		}

		// Token: 0x060000E6 RID: 230 RVA: 0x00011088 File Offset: 0x0000F288
		public static bool IsNullOrEmpty(this Array array)
		{
			return array == null || array.Length == 0;
		}

		// Token: 0x060000E7 RID: 231 RVA: 0x000110AC File Offset: 0x0000F2AC
		public static int check_software()
		{
			bool flag = Environment.OSVersion.Version.Major >= 6 && Program.DwmIsCompositionEnabled();
			int num;
			if (flag)
			{
				Process[] processes = Process.GetProcesses();
				string[] array = new string[]
				{
					"scnrec", "scnrecportable", "action_svc", "camrecorder", "aiseesoft screen recorder", "allcapture", "anymp4 screen recorder", "apowersoft screen recorder pro 2", "screen recorder 6", "fonepaw screen recorder",
					"smm_hypercam_business", "smartscreen", "obs64", "obs32", "ocam", "screenrecorder", "screen_recorder", "screen-recorder", "screenpresso",
					"screen.pressoportable", "snagit32", "snagit64", "anydesk", "teamviewer", "teamviewer_service", "bdcam", "iscrrec", "discord", "apeaksoft screen recorder"
				};
				foreach (Process process in processes)
				{
					string text = process.ProcessName;
					text = text.ToLower();
					foreach (string text2 in array)
					{
						bool flag2 = text.CompareTo(text2) == 0;
						if (flag2)
						{
							Process[] processesByName = Process.GetProcessesByName(text2);
							foreach (Process process2 in processesByName)
							{
								string text3 = process2.ProcessName;
								text3 = text3.ToLower();
								bool flag3 = text3 == text2;
								if (flag3)
								{
									try
									{
										process2.Kill();
										process2.Dispose();
										bool flag4 = text3 == "action_svc" || text3 == "scnrec" || text3 == "scnrecportable" || text3 == "apeaksoft screen recorder";
										if (flag4)
										{
											return 2;
										}
									}
									catch
									{
										bool flag5 = text3 == "action_svc" || text3 == "scnrec" || text3 == "scnrecportable" || text3 == "apeaksoft screen recorder";
										if (flag5)
										{
											return 2;
										}
									}
								}
							}
						}
					}
				}
				bool terminalServerSession = SystemInformation.TerminalServerSession;
				bool flag6 = terminalServerSession;
				if (flag6)
				{
					num = 3;
				}
				else
				{
					num = 0;
				}
			}
			else
			{
				num = 1;
			}
			return num;
		}

		// Token: 0x060000E8 RID: 232 RVA: 0x00011394 File Offset: 0x0000F594
		[STAThread]
		private static void Main(string[] args)
		{
			bool flag = !args.IsNullOrEmpty();
			if (flag)
			{
				Program.associatefile = args[0];
			}
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; } catch { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
			DateTimeZone dateTimeZone = DateTimeZoneProviders.Tzdb["Universal"];
			try
			{
				TcpClient tcpClient = new TcpClient("time.nist.gov", 13);
				using (StreamReader streamReader = new StreamReader(tcpClient.GetStream()))
				{
					string text = streamReader.ReadToEnd();
					string text2 = text.Substring(7, 17);
					DateTime dateTime = DateTime.ParseExact(text2, "yy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
					DateTime dateTime2 = new DateTime(dateTime.Year, dateTime.Month, dateTime.Day, dateTime.Hour, dateTime.Minute, dateTime.Second);
					DateTime dateTime3 = dateTime2.ToUniversalTime();
					Program.date_pc = string.Concat(new string[]
					{
						dateTime3.Year.ToString(),
						"/",
						dateTime3.Month.ToString(),
						"/",
						dateTime3.Day.ToString()
					});
				}
			}
			catch
			{
				LocalDate date = SystemClock.Instance.GetCurrentInstant().InZone(dateTimeZone).Date;
				Program.date_pc = string.Concat(new string[]
				{
					date.Year.ToString(),
					"/",
					date.Month.ToString(),
					"/",
					date.Day.ToString()
				});
			}
			Program.pfc = new PrivateFontCollection();
			int num = Resources.bnazanin.Length;
			byte[] bnazanin = Resources.bnazanin;
			IntPtr intPtr = Marshal.AllocCoTaskMem(num);
			Marshal.Copy(bnazanin, 0, intPtr, num);
			Program.pfc.AddMemoryFont(intPtr, num);
			Application.Run(new player());
		}

		// Token: 0x060000E9 RID: 233 RVA: 0x000115AC File Offset: 0x0000F7AC
		public static bool check_enviroment()
		{
			try
			{
				using (ManagementObjectSearcher managementObjectSearcher = new ManagementObjectSearcher("Select * from Win32_ComputerSystem"))
				{
					using (ManagementObjectCollection managementObjectCollection = managementObjectSearcher.Get())
					{
						foreach (ManagementBaseObject managementBaseObject in managementObjectCollection)
						{
							string text = managementBaseObject["Manufacturer"].ToString().ToLower();
							bool flag = (text == "microsoft corporation" && managementBaseObject["Model"].ToString().ToUpperInvariant().Contains("VIRTUAL")) || text.Contains("vmware") || managementBaseObject["Model"].ToString() == "VirtualBox";
							if (flag)
							{
								return true;
							}
						}
					}
				}
			}
			catch
			{
				return false;
			}
			return false;
		}


		/// <summary>true when the UI language is English (set by the player form).</summary>
		public static bool IsEnglishUi;

		/// <summary>UI-thread context, captured by the player form. Lets background threads show messages safely.</summary>
		public static SynchronizationContext UiContext;

		public static void PostToUi(Action a)
		{
			SynchronizationContext c = Program.UiContext;
			if (c != null) { c.Post(delegate { a(); }, null); } else { a(); }
		}

		private static int _violationShown;

		/// <summary>Called (from any thread) when screen-recorder / remote-desktop software was detected.</summary>
		public static void ReportProtectionViolation(int code)
		{
			if (Interlocked.Exchange(ref _violationShown, 1) == 1) { return; }
			Program.PostToUi(delegate
			{
				string m;
				if (code == 2) { m = Program.IsEnglishUi ? "Close screen-recording software and try again." : "نرم افزار های ضبط تصویر را ببندید و مجدد امتحان نمایید."; }
				else if (code == 3) { m = Program.IsEnglishUi ? "Close remote desktop and try again." : "ریموت دسکتاپ خود را ببندید و مجدد امتحان نمایید."; }
				else { m = Program.IsEnglishUi ? "Error 340: please report this code to support." : "خطای 340: کد خطا به پشتیبان اعلام شود"; }
				MessageBox.Show(m);
				Application.Exit();
			});
		}

		// Token: 0x040000DC RID: 220
		public static int cu_t_interval;

		// Token: 0x040000DD RID: 221
		public static int cu_t_duration;

		// Token: 0x040000DE RID: 222
		public static bool change_pos_sub_play;

		// Token: 0x040000DF RID: 223
		public static string AppName = "Lavin24Player";

		// Token: 0x040000E2 RID: 226
		public static Version version;

		// Token: 0x040000E8 RID: 232
		public static string water;

		// Token: 0x040000EA RID: 234
		public static int duration_show_s;

		// Token: 0x040000EB RID: 235
		public static int interval_show_s;

		// Token: 0x040000EC RID: 236
		public static string date_pc;

		// Token: 0x040000F3 RID: 243
		public static string associatefile = "";

		// Token: 0x040000F4 RID: 244
		public static PrivateFontCollection pfc;

		// Token: 0x040000F5 RID: 245
		public static bool playlist_ON = false;

		// Token: 0x040000F6 RID: 246
		public static bool position_random_sub = false;
	}
}
