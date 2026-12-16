using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AutoDuty.Configurations;
using AutoDuty.Data;
using AutoDuty.Helpers;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Automation;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using ECommons.PartyFunctions;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;

namespace AutoDuty.Multibox;

public static class MultiboxUtility
{
	[JsonObject(/*Could not decode attribute arguments.*/)]
	public class MultiboxConfiguration
	{
		[JsonIgnore]
		[field: JsonIgnore]
		public bool MultiBox
		{
			get;
			set
			{
				if (field != value)
				{
					field = value;
					Set(field);
				}
			}
		}

		internal bool SynchronizePath { get; set; } = true;

		public bool Host { get; set; }

		public string PipeName { get; set; } = "AutoDutyPipe";

		public string ServerName { get; set; } = ".";

		public TransportType TransportType { get; set; }

		public string ServerAddress { get; set; } = "127.0.0.1";

		public int ServerPort { get; set; } = 1716;
	}

	internal static class Server
	{
		internal record ClientInfo(ulong CID, string CName, ushort WorldId)
		{
			public string World
			{
				get
				{
					//IL_002a: Unknown result type (might be due to invalid IL or missing references)
					//IL_002f: Unknown result type (might be due to invalid IL or missing references)
					//IL_0032: Unknown result type (might be due to invalid IL or missing references)
					string text = field;
					if (text == null)
					{
						World row = Svc.Data.Excel.GetSheet<World>((Nullable)null, (string)null).GetRow((uint)WorldId);
						text = (field = row.Name.GetText());
					}
					return text;
				}
			}
		}

		public const int MAX_SERVERS = 3;

		private static readonly StreamString?[] streams = new StreamString[3];

		internal static readonly ClientInfo?[] clients = new ClientInfo[3];

		private static readonly Queue<string>[] messageQueues = new Queue<string>[3]
		{
			new Queue<string>(),
			new Queue<string>(),
			new Queue<string>()
		};

		internal static readonly DateTime[] keepAlives = new DateTime[3];

		internal static readonly bool[] stepConfirms = new bool[3];

		private static readonly bool[] deathConfirms = new bool[3];

		private static ITransport? transport;

		private static CancellationTokenSource? serverCts;

		public static void Set(bool on)
		{
			try
			{
				if (on)
				{
					StartServer();
				}
				else
				{
					StopServer();
				}
			}
			catch (Exception ex)
			{
				ErrorLog(ex.ToString());
			}
		}

		private static void StartServer()
		{
			try
			{
				if (transport == null)
				{
					transport = Config.TransportType switch
					{
						TransportType.NamedPipe => (ITransport?)new NamedPipeTransport(Config.PipeName), 
						TransportType.Tcp => new TcpTransport(Config.ServerPort), 
						_ => throw new NotImplementedException(Config.TransportType.ToString()), 
					};
					transport.StartServer();
					serverCts = new CancellationTokenSource();
					Task.Run(() =>
					{
						AcceptLoop(serverCts.Token);
					}, serverCts.Token);
					DebugLog($"Server started with {Config.TransportType} transport");
				}
			}
			catch (Exception value)
			{
				ErrorLog($"StartServer error: {value}");
			}
		}

		private unsafe static void StopServer()
		{
			try
			{
				serverCts?.Cancel();
				transport?.StopServer();
				transport?.Dispose();
				transport = null;
				serverCts = null;
				for (int i = 0; i < 3; i++)
				{
					streams[i] = null;
					clients[i] = null;
					messageQueues[i].Clear();
					keepAlives[i] = DateTime.MinValue;
					stepConfirms[i] = false;
				}
				if (!AutoDuty.InDungeon)
				{
					Chat.ExecuteCommand("/partycmd breakup");
					SchedulerHelper.ScheduleAction("MultiboxServer PartyBreakup Accept", () =>
					{
						//IL_0005: Unknown result type (might be due to invalid IL or missing references)
						//IL_000a: Unknown result type (might be due to invalid IL or missing references)
						Utf8String inviterName = ((InfoProxyPartyInvite)InfoProxyPartyInvite.Instance()).InviterName;
						if (UniversalParty.Length <= 1)
						{
							SchedulerHelper.DescheduleAction("MultiboxServer PartyBreakup Accept");
						}
						else
						{
							if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectYesno", out AtkUnitBase* AddonPtr) && GenericHelpers.IsAddonReady(AddonPtr))
							{
								AddonMaster.SelectYesno selectYesno = new AddonMaster.SelectYesno(AddonPtr);
								if (selectYesno.Text.Contains(((object)inviterName/*cast due to constrained. prefix*/).ToString()))
								{
									selectYesno.Yes();
								}
								else
								{
									selectYesno.No();
								}
							}
							if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("Social", out AtkUnitBase* AddonPtr2) && GenericHelpers.IsAddonReady(AddonPtr2))
							{
								ErrorLog("/partycmd breakup opened the party menu instead");
								SchedulerHelper.DescheduleAction("MultiboxServer PartyBreakup Accept");
							}
						}
					}, 500, runOnce: false);
				}
				DebugLog("Server stopped");
			}
			catch (Exception value)
			{
				ErrorLog($"StopServer error: {value}");
			}
		}

		private static async void AcceptLoop(CancellationToken ct)
		{
			try
			{
				while (!ct.IsCancellationRequested)
				{
					Stream s = await transport.AcceptConnectionAsync(ct);
					int num = -1;
					for (int i = 0; i < 3; i++)
					{
						if (streams[i] == null)
						{
							num = i;
							break;
						}
					}
					if (num == -1)
					{
						try
						{
							await s.DisposeAsync();
						}
						catch (Exception ex)
						{
							ErrorLog(ex.ToString());
						}
					}
					else
					{
						streams[num] = new StreamString(s);
						int capturedIdx = num;
						Task.Run(() =>
						{
							ConnectionHandler(s, capturedIdx, ct);
						}, ct);
					}
				}
			}
			catch (OperationCanceledException)
			{
				DebugLog("AcceptLoop ended due to cancellation");
			}
			catch (Exception value)
			{
				ErrorLog($"AcceptLoop error: {value}");
			}
		}

		private unsafe static async void ConnectionHandler(Stream stream, int index, CancellationToken ct)
		{
			try
			{
				await using (stream)
				{
					if (streams[index] == null)
					{
						return;
					}
					StreamString ss = streams[index];
					ss.WriteString("AD_Server_Auth!");
					if (ss.ReadString() != "AD_Client_Auth!")
					{
						return;
					}
					DebugLog($"Client {index} authenticated");
					keepAlives[index] = DateTime.Now;
					Task sendTask = Task.Run(async () =>
					{
						await ServerSendThread(index, ct);
					}, ct);
					while (!ct.IsCancellationRequested && !sendTask.IsCompleted)
					{
						await Task.Delay(100, ct);
						string text = ss.ReadString().Trim();
						string[] array = text.Split("|");
						string text2 = array[0];
						if (text2 != null)
						{
							int length = text2.Length;
							if (length <= 7)
							{
								if (length == 0)
								{
									if (text.Length == 0)
									{
										DebugLog($"Client {index} closed the connection.");
										return;
									}
									goto IL_045d;
								}
								if (length != 5)
								{
									if (length != 7 || !(text2 == "UNDEATH"))
									{
										goto IL_045d;
									}
									deathConfirms[index] = false;
								}
								else
								{
									if (!(text2 == "DEATH"))
									{
										goto IL_045d;
									}
									deathConfirms[index] = true;
									CheckDeaths();
								}
							}
							else if (length != 10)
							{
								if (length != 14)
								{
									if (length != 19 || !(text2 == "KEEP_ALIVE received"))
									{
										goto IL_045d;
									}
								}
								else
								{
									if (!(text2 == "STEP_COMPLETED"))
									{
										goto IL_045d;
									}
									stepConfirms[index] = true;
									CheckStepProgress();
								}
							}
							else
							{
								char c = text2[0];
								if (c != 'C')
								{
									if (c != 'K' || !(text2 == "KEEP_ALIVE"))
									{
										goto IL_045d;
									}
									ss.WriteString("KEEP_ALIVE received");
								}
								else
								{
									if (!(text2 == "CLIENT_CID"))
									{
										goto IL_045d;
									}
									clients[index] = new ClientInfo(ulong.Parse(array[1]), array[2], ushort.Parse(array[3]));
									IFramework framework = Svc.Framework;
									Action action = () =>
									{
										//IL_008b: Unknown result type (might be due to invalid IL or missing references)
										//IL_0090: Unknown result type (might be due to invalid IL or missing references)
										ClientInfo clientInfo = clients[index];
										DebugLog($"Client Identification received: {clientInfo.CID} {clientInfo.CName} {clientInfo.WorldId}");
										if (!PartyHelper.IsPartyMember(clientInfo.CID))
										{
											if (clientInfo.WorldId == Player.CurrentWorld.RowId)
											{
												((InfoProxyPartyInvite)InfoProxyPartyInvite.Instance()).InviteToParty(clientInfo.CID, clientInfo.CName, clientInfo.WorldId);
											}
											else
											{
												((InfoProxyPartyInvite)InfoProxyPartyInvite.Instance()).InviteToPartyContentId(clientInfo.CID, (ushort)0);
											}
											ss.WriteString("PARTY_INVITE");
										}
										stepConfirms[index] = false;
									};
									CancellationToken cancellationToken = ct;
									framework.RunOnTick(action, default(TimeSpan), 0, cancellationToken);
								}
							}
							keepAlives[index] = DateTime.Now;
							continue;
						}
						goto IL_045d;
						IL_045d:
						ss.WriteString($"Unknown Message from {index}: {text}");
					}
				}
			}
			catch (OperationCanceledException)
			{
				DebugLog($"Connection handler ended due to cancellation {index}");
			}
			catch (Exception ex2)
			{
				ErrorLog($"ConnectionHandler error {index}: {ex2.Message}\n{ex2.StackTrace}");
			}
			finally
			{
				streams[index] = null;
				clients[index] = null;
			}
		}

		private static async Task ServerSendThread(int index, CancellationToken ct)
		{
			_ = 1;
			try
			{
				DebugLog("SEND Initialized with " + index);
				while (!ct.IsCancellationRequested && streams[index] != null)
				{
					if (messageQueues[index].Count > 0)
					{
						string outString = messageQueues[index].Dequeue();
						streams[index]?.WriteString(outString);
					}
					else if ((DateTime.Now - keepAlives[index]).TotalSeconds > 15.0)
					{
						streams[index]?.WriteString("KEEP_ALIVE");
						await Task.Delay(1000, ct);
					}
					await Task.Delay(100, ct);
				}
			}
			catch (OperationCanceledException)
			{
				DebugLog($"SendLoop ended due to cancellation for {index}");
			}
			catch (Exception ex2)
			{
				ErrorLog($"SERVER SEND ERROR for {index}: " + ex2);
			}
		}

		public static bool AllInParty()
		{
			for (int i = 0; i < 3; i++)
			{
				if (clients[i] == null || !PartyHelper.IsPartyMember(clients[i].CID))
				{
					return false;
				}
			}
			return true;
		}

		public static void CheckDeaths()
		{
			if (deathConfirms.All((bool x) => x) && Player.IsDead)
			{
				for (int num = 0; num < deathConfirms.Length; num++)
				{
					deathConfirms[num] = false;
				}
				DebugLog("All dead");
				SendToAllClients("DEATH_RESET");
			}
			else
			{
				DebugLog("Not all clients are dead yet, waiting for more death.");
			}
		}

		public static void CheckStepProgress()
		{
			if (((AutoDuty.Plugin.Stage != Enums.Stage.Looping && AutoDuty.Plugin.indexer >= 0 && AutoDuty.Plugin.indexer < AutoDuty.Plugin.Actions.Count && AutoDuty.Plugin.Actions[AutoDuty.Plugin.indexer].Tag == Enums.ActionTag.Treasure) || stepConfirms.All((bool x) => x)) && stepBlock)
			{
				for (int num = 0; num < stepConfirms.Length; num++)
				{
					stepConfirms[num] = false;
				}
				DebugLog("All clients completed the step");
				stepBlock = false;
			}
			else
			{
				DebugLog("Not all clients have completed the step yet, waiting for more confirmations.");
			}
		}

		public static void SendStepStart()
		{
			DebugLog("Synchronizing Clients to Server step");
			SendToAllClients($"{"STEP_START"}|{AutoDuty.Plugin.indexer}");
		}

		public static void ExitDuty()
		{
			DebugLog("exiting duty");
			SendToAllClients("DUTY_EXIT");
			for (int i = 0; i < stepConfirms.Length; i++)
			{
				stepConfirms[i] = false;
			}
		}

		public static void Queue()
		{
			DebugLog("Queue initiated");
			SendToAllClients("DUTY_QUEUE");
			for (int i = 0; i < stepConfirms.Length; i++)
			{
				stepConfirms[i] = false;
			}
			stepBlock = false;
		}

		public static void SendPath()
		{
			SendToAllClients("PATH_STEPS|" + JsonConvert.SerializeObject((object)AutoDuty.Plugin.Actions, ConfigurationMain.JsonSerializerSettings));
		}

		private static void SendToAllClients(string message)
		{
			DebugLog("Enqueuing to send: " + message);
			Queue<string>[] array = messageQueues;
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Enqueue(message);
			}
		}
	}

	internal static class Client
	{
		private static StreamString? clientSS;

		private static CancellationTokenSource? clientCts;

		public static void Set(bool on)
		{
			if (on)
			{
				clientCts = new CancellationTokenSource();
				Task.Run(() =>
				{
					ClientConnectionThread(clientCts.Token);
				}, clientCts.Token);
				return;
			}
			try
			{
				clientCts?.Cancel();
			}
			catch (Exception ex)
			{
				ErrorLog(ex.ToString());
			}
			clientSS = null;
			clientCts = null;
		}

		private unsafe static async void ClientConnectionThread(CancellationToken ct)
		{
			try
			{
				using ITransport transport = Config.TransportType switch
				{
					TransportType.NamedPipe => (ITransport)new NamedPipeTransport(Config.PipeName, Config.ServerName), 
					TransportType.Tcp => new TcpTransport(Config.ServerAddress, Config.ServerPort), 
					_ => throw new NotImplementedException(Config.TransportType.ToString()), 
				};
				DebugLog($"Connecting to server ({Config.TransportType})...\n");
				await using Stream ioStream = await transport.ConnectToServerAsync(ct);
				clientSS = new StreamString(ioStream);
				if (!(clientSS.ReadString() == "AD_Server_Auth!"))
				{
					return;
				}
				clientSS.WriteString("AD_Client_Auth!");
				IFramework framework = Svc.Framework;
				Action action = () =>
				{
					//IL_005f: Unknown result type (might be due to invalid IL or missing references)
					//IL_0064: Unknown result type (might be due to invalid IL or missing references)
					if (Player.CID != 0L)
					{
						clientSS.WriteString($"{"CLIENT_CID"}|{Player.CID}|{Player.Name}|{Player.CurrentWorld.RowId}");
					}
				};
				CancellationToken cancellationToken = ct;
				framework.RunOnTick(action, default(TimeSpan), 0, cancellationToken);
				Task.Run(() =>
				{
					ClientKeepAliveThread(ct);
				}, ct);
				while (!ct.IsCancellationRequested)
				{
					string text = clientSS.ReadString().Trim();
					string[] array = text.Split("|");
					switch (array[0])
					{
					case "":
						if (text.Length == 0)
						{
							DebugLog("Server closed the connection.");
							return;
						}
						break;
					case "STEP_START":
					{
						if (int.TryParse(array[1], out var result))
						{
							AutoDuty.Plugin.indexer = result;
							stepBlock = false;
							AutoDuty.Plugin.Stage = Enums.Stage.Idle;
							AutoDuty.Plugin.Stage = Enums.Stage.Reading_Path;
						}
						continue;
					}
					case "KEEP_ALIVE":
						clientSS.WriteString("KEEP_ALIVE received");
						continue;
					case "DUTY_QUEUE":
						QueueHelper.InvokeAcceptOnly();
						continue;
					case "DUTY_EXIT":
						stepBlock = false;
						ActiveHelperBase<ExitDutyHelper, LoopActionConfigBare>.Invoke();
						continue;
					case "PARTY_INVITE":
						SchedulerHelper.ScheduleAction("MultiboxClient PartyInvite Accept", () =>
						{
							//IL_0013: Unknown result type (might be due to invalid IL or missing references)
							//IL_0018: Unknown result type (might be due to invalid IL or missing references)
							if (UniversalParty.Length > 1)
							{
								PartyHelper.LeaveParty();
							}
							else
							{
								Utf8String inviterName = ((InfoProxyPartyInvite)InfoProxyPartyInvite.Instance()).InviterName;
								if (((InfoProxyPartyInvite)InfoProxyPartyInvite.Instance()).InviterWorldId != 0 && UniversalParty.Length <= 1 && GenericHelpers.TryGetAddonByName<AtkUnitBase>("SelectYesno", out AtkUnitBase* AddonPtr) && GenericHelpers.IsAddonReady(AddonPtr))
								{
									AddonMaster.SelectYesno selectYesno = new AddonMaster.SelectYesno(AddonPtr);
									if (selectYesno.Text.Contains(((object)inviterName/*cast due to constrained. prefix*/).ToString()))
									{
										selectYesno.Yes();
										SchedulerHelper.DescheduleAction("MultiboxClient PartyInvite Accept");
									}
									else
									{
										selectYesno.No();
									}
								}
							}
						}, 500, runOnce: false);
						continue;
					case "PATH_STEPS":
					{
						List<Classes.PathAction> list = JsonConvert.DeserializeObject<List<Classes.PathAction>>(text.Substring(array[0].Length + 1), ConfigurationMain.JsonSerializerSettings);
						if (list != null && list.Count > 0)
						{
							DebugLog("setting steps from host");
							AutoDuty.Plugin.Actions = list;
						}
						continue;
					}
					case "KEEP_ALIVE received":
						continue;
					}
					ErrorLog("Unknown response: " + text);
				}
			}
			catch (OperationCanceledException)
			{
				DebugLog("ClientConnection ended due to cancellation");
			}
			catch (Exception ex2)
			{
				ErrorLog("Client ERROR: " + ex2.Message + "\n" + ex2.StackTrace);
			}
			finally
			{
				Config.MultiBox = false;
			}
		}

		private static async void ClientKeepAliveThread(CancellationToken ct)
		{
			_ = 1;
			try
			{
				await Task.Delay(1000, ct);
				while (!ct.IsCancellationRequested && clientSS != null)
				{
					clientSS?.WriteString("KEEP_ALIVE");
					await Task.Delay(10000, ct);
				}
			}
			catch (OperationCanceledException)
			{
				DebugLog("ClientKeepalive ended due to cancellation");
			}
			catch (Exception ex2)
			{
				ErrorLog("Client KEEPALIVE Error: " + ex2);
			}
		}

		public static void SendStepCompleted()
		{
			if (clientSS == null)
			{
				DebugLog("Client not connected, cannot send step completed.");
				return;
			}
			AutoDuty.Plugin.action = "Waiting for others";
			clientSS.WriteString("STEP_COMPLETED");
			DebugLog("Step completed sent to server.");
		}

		public static void SendDeath(bool dead)
		{
			if (clientSS == null)
			{
				DebugLog("Client not connected, cannot send death.");
				return;
			}
			clientSS.WriteString(dead ? "DEATH" : "UNDEATH");
			DebugLog("Death sent to server.");
		}
	}

	private class StreamString(Stream ioStream)
	{
		private readonly UnicodeEncoding streamEncoding = new UnicodeEncoding();

		public string ReadString()
		{
			int num = ioStream.ReadByte();
			int num2 = ioStream.ReadByte();
			if (num == -1 || num2 == -1)
			{
				DebugLog("End of stream reached.");
				return string.Empty;
			}
			int num3 = num * 256 + num2;
			byte[] array = new byte[num3];
			int num4;
			for (int i = 0; i < num3; i += num4)
			{
				num4 = ioStream.Read(array, i, num3 - i);
				if (num4 == 0)
				{
					ErrorLog("Stream closed unexpectedly");
					return string.Empty;
				}
			}
			string text = streamEncoding.GetString(array);
			DebugLog("Reading: " + text);
			return text;
		}

		public int WriteString(string outString)
		{
			DebugLog("Writing: " + outString);
			byte[] bytes = streamEncoding.GetBytes(outString);
			int num = bytes.Length;
			if (num > 65535)
			{
				throw new ArgumentException("String too long to write to stream");
			}
			ioStream.WriteByte((byte)(num / 256));
			ioStream.WriteByte((byte)(num & 0xFF));
			ioStream.Write(bytes, 0, num);
			ioStream.Flush();
			return bytes.Length + 2;
		}
	}

	private const string SERVER_AUTH_KEY = "AD_Server_Auth!";

	private const string CLIENT_AUTH_KEY = "AD_Client_Auth!";

	private const string CLIENT_CID_KEY = "CLIENT_CID";

	private const string PARTY_INVITE = "PARTY_INVITE";

	private const string KEEPALIVE_KEY = "KEEP_ALIVE";

	private const string KEEPALIVE_RESPONSE_KEY = "KEEP_ALIVE received";

	private const string DUTY_QUEUE_KEY = "DUTY_QUEUE";

	private const string DUTY_EXIT_KEY = "DUTY_EXIT";

	private const string DEATH_KEY = "DEATH";

	private const string UNDEATH_KEY = "UNDEATH";

	private const string DEATH_RESET_KEY = "DEATH_RESET";

	private const string PATH_STEPS = "PATH_STEPS";

	private const string STEP_COMPLETED = "STEP_COMPLETED";

	private const string STEP_START = "STEP_START";

	internal static bool stepBlock;

	public static MultiboxConfiguration Config => ConfigurationMain.Instance.multibox;

	public static bool MultiboxBlockingNextStep
	{
		get
		{
			if (!Config.MultiBox)
			{
				return false;
			}
			return stepBlock;
		}
		set
		{
			DebugLog($"blocking step: {stepBlock} to {value}");
			if (!Config.MultiBox)
			{
				return;
			}
			if (!value && Config.Host)
			{
				Server.SendStepStart();
			}
			if (stepBlock == value)
			{
				return;
			}
			stepBlock = value;
			if (stepBlock)
			{
				if (Config.Host)
				{
					AutoDuty.Plugin.action = "Waiting for clients";
					Server.CheckStepProgress();
				}
				else
				{
					Client.SendStepCompleted();
				}
			}
		}
	}

	public static void IsDead(bool dead)
	{
		if (!Config.MultiBox)
		{
			if (!Config.Host)
			{
				Client.SendDeath(dead);
			}
			else
			{
				Server.CheckDeaths();
			}
		}
	}

	public static void Set(bool on)
	{
		if (on)
		{
			AutoDuty.Configuration.Meta.DutyModeEnum = Enums.DutyMode.Regular;
		}
		if (Config.Host)
		{
			Server.Set(on);
		}
		else
		{
			Client.Set(on);
		}
	}

	private static void DebugLog(string message)
	{
		Svc.Log.Debug("Pipe Connection: " + message, Array.Empty<object>());
	}

	private static void ErrorLog(string message)
	{
		Svc.Log.Error("Pipe Connection: " + message, Array.Empty<object>());
	}
}
