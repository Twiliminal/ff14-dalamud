using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.Logging;
using Questionable.Domain;
using Questionable.Model.Questing;
using Questionable.Utils;

namespace Questionable.Controller;

internal sealed class QuestPriorityManager(QuestRegistry questRegistry, ILogger<QuestPriorityManager> logger, IChatGui chatGui)
{
	private const char ClipboardSeparator = ';';

	private readonly List<Quest> _quests = new List<Quest>();

	private readonly HashSet<ElementId> _acceptOnly = new HashSet<ElementId>();

	public IReadOnlyList<Quest> Quests => _quests;

	public int Count => _quests.Count;

	public bool IsEmpty => _quests.Count == 0;

	public IEnumerable<Quest> AcceptOnlyQuests => _quests.Where((Quest q) => _acceptOnly.Contains(q.Id));

	public bool HasPendingAcceptOnly => _acceptOnly.Count > 0;

	public bool IsAcceptOnly(ElementId elementId)
	{
		return _acceptOnly.Contains(elementId);
	}

	public void MarkAcceptOnly(ElementId elementId)
	{
		Add(elementId);
		if (Contains(elementId))
		{
			_acceptOnly.Add(elementId);
		}
	}

	public void ClearAcceptOnly(ElementId elementId)
	{
		_acceptOnly.Remove(elementId);
	}

	public void ClearAllAcceptOnly()
	{
		_acceptOnly.Clear();
	}

	public bool Contains(Quest quest)
	{
		return _quests.Any((Quest q) => q.Id == quest.Id);
	}

	public bool Contains(ElementId elementId)
	{
		return _quests.Any((Quest q) => q.Id == elementId);
	}

	public bool Add(Quest quest)
	{
		if (_quests.Contains(quest))
		{
			return false;
		}
		_quests.Add(quest);
		return true;
	}

	public bool Add(ElementId elementId)
	{
		if (questRegistry.TryGetQuest(elementId, out Quest quest) && !_quests.Contains(quest))
		{
			_quests.Add(quest);
		}
		return true;
	}

	public bool Insert(int index, ElementId elementId)
	{
		try
		{
			if (questRegistry.TryGetQuest(elementId, out Quest quest) && !_quests.Contains(quest))
			{
				_quests.Insert(index, quest);
			}
			return true;
		}
		catch (Exception exception)
		{
			logger.LogError(exception, "Failed to insert quest in priority list");
			chatGui.PrintError(LocalizeShortcut._L("Failed to insert quest in priority list, please check /xllog for details."), CommandHandler.MessageTag, (ushort?)(ushort)576);
			return false;
		}
	}

	public void Remove(Quest quest)
	{
		Remove(quest.Id);
	}

	public void Remove(ElementId elementId)
	{
		int num = _quests.FindIndex((Quest q) => q.Id == elementId);
		if (num != -1)
		{
			if (num >= _quests.Count)
			{
				num = 0;
			}
			logger.LogDebug($"Removing {num}: {_quests[num].Info.Name}");
			_quests.RemoveAt(num);
		}
		_acceptOnly.Remove(elementId);
	}

	public void Move(int oldIndex, int newIndex)
	{
		if (oldIndex >= 0 && oldIndex < _quests.Count && newIndex >= 0 && newIndex < _quests.Count)
		{
			Quest item = _quests[oldIndex];
			_quests.RemoveAt(oldIndex);
			_quests.Insert(newIndex, item);
		}
	}

	public void RemoveCompleted(Func<ElementId, bool> isComplete, Func<ElementId, bool> isAccepted)
	{
		_quests.RemoveAll((Quest q) => isComplete(q.Id));
		_quests.RemoveAll((Quest q) => _acceptOnly.Contains(q.Id) && isAccepted(q.Id));
		_acceptOnly.RemoveWhere((ElementId id) => _quests.All((Quest q) => q.Id != id));
	}

	public void Clear()
	{
		_quests.Clear();
		_acceptOnly.Clear();
	}

	public void Import(IEnumerable<ElementId> questElements)
	{
		foreach (ElementId questElement in questElements)
		{
			if (questRegistry.TryGetQuest(questElement, out Quest quest) && !_quests.Contains(quest))
			{
				_quests.Add(quest);
			}
		}
	}

	public string Export()
	{
		return string.Join(';', _quests.Select((Quest x) => x.Id.ToString()));
	}
}
