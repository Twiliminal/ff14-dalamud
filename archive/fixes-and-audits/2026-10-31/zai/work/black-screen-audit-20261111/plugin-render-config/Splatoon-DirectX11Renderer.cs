using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameFunctions.VirtualTableClassifier;
using ECommons.MathHelpers;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Splatoon.Serializables;
using Splatoon.SplatoonScripting;
using Splatoon.Structures;
using Splatoon.Utility;

namespace Splatoon.RenderEngines.DirectX11;

public sealed class DirectX11Renderer : RenderEngine
{
	private DirectX11Scene DirectX11Scene;

	internal override RenderEngineKind RenderEngineKind { get; } = RenderEngineKind.DirectX11;

	internal DirectX11Renderer()
	{
		if (!Enabled)
		{
			LoadError = new RenderEngineDisabledException();
			return;
		}
		try
		{
			if (Utils.IsLinux() && !Splatoon.P.Config.DX11EnabledOnMacLinux && !Splatoon.P.ForceLoadDX11)
			{
				throw new InvalidOperationException("DirectX11 renderer was disabled because Mac/Linux was detected and user has not allowed it to be loaded.");
			}
			DirectX11Scene = new DirectX11Scene(this);
		}
		catch (Exception ex)
		{
			Exception e = (LoadError = ex);
			e.Log();
		}
	}

	public override void Dispose()
	{
		GenericHelpers.Safe(() =>
		{
			DirectX11Scene?.Dispose();
		});
	}

	internal void DrawCircle(Layout layout, Element e, float x, float y, float z, float r, float angle, IGameObject go = null)
	{
		float num = x + e.offX;
		float num2 = y + e.offY;
		if (e.includeRotation)
		{
			Vector3 vector = Utils.RotatePoint(x, y, 0f - angle + e.AdditionalRotation, new Vector3(x - e.offX, y + e.offY, z));
			num = vector.X;
			num2 = vector.Y;
		}
		if (e.tether && !e.ShouldSkipDraw(layout) && Splatoon.P.Draw)
		{
			Vector3 vector2 = new Vector3(num, z + e.offZ, num2);
			Vector3 vector3 = Utils.XZY(Utils.GetPlayerPositionXZY());
			if (e.ExtraTetherLength > 0f)
			{
				vector3 += Vector3.Normalize(vector3 - vector2) * e.ExtraTetherLength;
			}
			DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectLine(e.GetUniqueId(go), vector2, vector3, 0f, e.GetDisplayStyleWithOverride(), e.LineEndA, e.LineEndB));
		}
		if (layout != null && e.IsCapturing)
		{
			AddCapturedObject(layout, e, new Vector3(num, z + e.offZ, num2));
		}
		if (e.ShouldSkipDraw(layout) || !Splatoon.P.Draw || !LayoutUtils.ShouldDraw(num, Utils.GetPlayerPositionXZY().X, num2, Utils.GetPlayerPositionXZY().Y))
		{
			return;
		}
		if (r > 0f)
		{
			if (e.Donut > 0f)
			{
				DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectDonut(e.GetUniqueId(go), new Vector3(num, z + e.offZ, num2), r, e.Donut, e.GetDisplayStyleWithOverride(go)));
			}
			else
			{
				DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectCircle(e.GetUniqueId(go), new Vector3(num, z + e.offZ, num2), r, e.GetDisplayStyleWithOverride(go)));
			}
		}
		else
		{
			DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectDot(e.GetUniqueId(go), num, z + e.offZ, num2, e.thicc, e.color));
		}
		DrawText(e, go, num, num2, z);
	}

	private void DrawText(Element element, IGameObject associatedGameObject, float cx, float cy, float z)
	{
		if (element.overlayTextIntl.Get(element.overlayText).Length > 0)
		{
			string s = element.overlayTextIntl.Get(element.overlayText);
			s = s.ProcessPlaceholders(associatedGameObject, element);
			DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectText(element.GetUniqueId(associatedGameObject), cx, cy, z + element.offZ + element.overlayVOffset, s, element.overlayBGColor, element.overlayTextColor, element.overlayFScale));
		}
	}

	internal void DrawCone(Layout layout, Element e, Vector3 origin, float? radius = null, float baseAngle = 0f, IGameObject go = null)
	{
		if (e.coneAngleMax <= e.coneAngleMin)
		{
			return;
		}
		float num = 0f - baseAngle + e.AdditionalRotation + e.coneAngleMin.DegreesToRadians();
		float num2 = 0f - baseAngle + e.AdditionalRotation + e.coneAngleMax.DegreesToRadians();
		if (num2 - num >= (float)Math.PI * 2f)
		{
			num = 0f;
			num2 = (float)Math.PI * 2f;
		}
		Vector3 vector = Utils.XZY(Utils.RotatePoint(origin.X, origin.Y, 0f - baseAngle, origin + new Vector3(0f - e.offX, e.offY, e.offZ)));
		if (layout != null && e.IsCapturing)
		{
			AddCapturedObject(layout, e, new Vector3(vector.X, vector.Z, vector.Y));
		}
		if (e.ShouldSkipDraw(layout) || !Splatoon.P.Draw || !LayoutUtils.ShouldDraw(vector.X, Utils.GetPlayerPositionXZY().X, vector.Z, Utils.GetPlayerPositionXZY().Y))
		{
			return;
		}
		float num3 = 0f;
		float num4 = radius ?? e.radius;
		if (e.Donut > 0f)
		{
			num3 = num4;
			num4 = num3 + e.Donut;
		}
		if (e.tether && !e.ShouldSkipDraw(layout) && Splatoon.P.Draw)
		{
			Vector3 vector2 = Utils.XZY(Utils.GetPlayerPositionXZY());
			if (e.ExtraTetherLength > 0f)
			{
				vector2 += Vector3.Normalize(vector2 - vector) * e.ExtraTetherLength;
			}
			DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectLine(e.GetUniqueId(go), vector, vector2, 0f, e.GetDisplayStyleWithOverride(), e.LineEndA, e.LineEndB));
		}
		DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectFan(e.GetUniqueId(go), vector, num3, num4, num, num2, e.GetDisplayStyleWithOverride(go)));
		DrawText(e, null, vector.X, vector.Z, vector.Y);
	}

	internal void AddRotatedLine(Layout layout, Vector3 tPos, float angle, Element e, float aradius, float hitboxRadius, IGameObject go = null)
	{
		if (e.includeRotation)
		{
			if (aradius == 0f)
			{
				var (vector, vector2) = CommonRenderUtils.GetRotatedPointsForZeroRadius(tPos, e, hitboxRadius, angle);
				if (layout != null && e.IsCapturing)
				{
					AddCapturedObject(layout, e, new Vector3(vector.X, vector.Z, vector.X));
				}
				if (!e.ShouldSkipDraw(layout) && Splatoon.P.Draw && (LayoutUtils.ShouldDraw(vector.X, Utils.GetPlayerPositionXZY().X, vector.Y, Utils.GetPlayerPositionXZY().Y) || LayoutUtils.ShouldDraw(vector2.X, Utils.GetPlayerPositionXZY().X, vector2.Y, Utils.GetPlayerPositionXZY().Y)))
				{
					DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectLine(e.GetUniqueId(go), vector.X, vector.Y, vector.Z, vector2.X, vector2.Y, vector2.Z, e.thicc, e.color, e.LineEndA, e.LineEndB));
				}
				return;
			}
			Vector3 point = Utils.RotatePoint(tPos.X, tPos.Y, 0f - angle + e.AdditionalRotation, new Vector3(tPos.X + (0f - e.refX), tPos.Y + e.refY, tPos.Z + e.refZ));
			Vector3 point2 = Utils.RotatePoint(tPos.X, tPos.Y, 0f - angle + e.AdditionalRotation, new Vector3(tPos.X + (0f - e.offX), tPos.Y + e.offY, tPos.Z + e.offZ));
			if (layout != null && e.IsCapturing)
			{
				AddCapturedObject(layout, e, new Vector3(point.X, point.Z, point.X));
			}
			if (!e.ShouldSkipDraw(layout) && Splatoon.P.Draw && (LayoutUtils.ShouldDraw(point.X, Utils.GetPlayerPositionXZY().X, point.Y, Utils.GetPlayerPositionXZY().Y) || LayoutUtils.ShouldDraw(point2.X, Utils.GetPlayerPositionXZY().X, point2.Y, Utils.GetPlayerPositionXZY().Y)))
			{
				DirectX11DisplayObjects.DisplayObjectLine item = new DirectX11DisplayObjects.DisplayObjectLine(e.GetUniqueId(go), Utils.XZY(point), Utils.XZY(point2), aradius, e.GetDisplayStyleWithOverride(go), e.LineEndA, e.LineEndB);
				DisplayObjects.Add(item);
			}
		}
		else if (aradius == 0f)
		{
			var (vector3, vector4) = CommonRenderUtils.GetNonRotatedPointsForZeroRadius(tPos, e, hitboxRadius, angle);
			if (layout != null && e.IsCapturing)
			{
				AddCapturedObject(layout, e, new Vector3(vector3.X, vector3.Z, vector3.X));
			}
			if (!e.ShouldSkipDraw(layout) && Splatoon.P.Draw && (LayoutUtils.ShouldDraw(vector3.X, Utils.GetPlayerPositionXZY().X, vector3.Y, Utils.GetPlayerPositionXZY().Y) || LayoutUtils.ShouldDraw(vector4.X, Utils.GetPlayerPositionXZY().X, vector4.Y, Utils.GetPlayerPositionXZY().Y)))
			{
				DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectLine(e.GetUniqueId(go), vector3.X, vector3.Y, vector3.Z, vector4.X, vector4.Y, vector4.Z, e.thicc, e.color, e.LineEndA, e.LineEndB));
			}
		}
		else
		{
			Vector3 point3 = new Vector3(tPos.X + e.refX, tPos.Y + e.refY, tPos.Z + e.refZ);
			Vector3 point4 = new Vector3(tPos.X + e.offX, tPos.Y + e.offY, tPos.Z + e.offZ);
			if (layout != null && e.IsCapturing)
			{
				AddCapturedObject(layout, e, new Vector3(point3.X, point3.Z, point3.X));
			}
			if (!e.ShouldSkipDraw(layout) && Splatoon.P.Draw && (LayoutUtils.ShouldDraw(point3.X, Utils.GetPlayerPositionXZY().X, point3.Y, Utils.GetPlayerPositionXZY().Y) || LayoutUtils.ShouldDraw(point4.X, Utils.GetPlayerPositionXZY().X, point4.Y, Utils.GetPlayerPositionXZY().Y)))
			{
				DirectX11DisplayObjects.DisplayObjectLine item2 = new DirectX11DisplayObjects.DisplayObjectLine(e.GetUniqueId(go), Utils.XZY(point3), Utils.XZY(point4), aradius, e.GetDisplayStyleWithOverride(go), e.LineEndA, e.LineEndB);
				DisplayObjects.Add(item2);
			}
		}
	}

	internal unsafe override bool ProcessElement(Element element, Layout layout = null, bool forceEnable = false)
	{
		bool result = false;
		if (!element.Enabled && !forceEnable)
		{
			return result;
		}
		Splatoon.P.ElementAmount++;
		float num = element.radius;
		if (element.type == 0)
		{
			foreach (CommonRenderUtils.RefCoords item in CommonRenderUtils.ProcessFixedPositionShape(element, layout))
			{
				if (layout == null || !layout.UseDistanceLimit || LayoutUtils.CheckDistanceCondition(layout, item.refX, item.refY, item.refZ))
				{
					result = true;
					DrawCircle(layout, element, item.refX, item.refY, item.refZ, num, 0f);
				}
			}
		}
		else if (element.type == 1 || element.type == 3 || element.type == 4)
		{
			if (element.includeOwnHitbox)
			{
				num += ((IGameObject)Splatoon.BasePlayer).HitboxRadius;
			}
			if (element.refActorType == 1 && LayoutUtils.CheckCharacterAttributes(element, (IGameObject)(object)Splatoon.BasePlayer, ignoreVisibility: true))
			{
				result = true;
				if (element.type == 1)
				{
					Vector3 playerPositionXZY = Utils.GetPlayerPositionXZY();
					DrawCircle(layout, element, playerPositionXZY.X, playerPositionXZY.Y, playerPositionXZY.Z, num, element.includeRotation ? ((IGameObject)(object)Splatoon.BasePlayer).GetRotationWithOverride(layout, element) : 0f, (IGameObject)(object)Splatoon.BasePlayer);
				}
				else if (element.type == 3)
				{
					AddRotatedLine(layout, Utils.GetPlayerPositionXZY(), ((IGameObject)(object)Splatoon.BasePlayer).GetRotationWithOverride(layout, element), element, num, 0f, (IGameObject)(object)Splatoon.BasePlayer);
				}
				else if (element.type == 4)
				{
					DrawCone(layout, element, Utils.GetPlayerPositionXZY(), num, ((IGameObject)(object)Splatoon.BasePlayer).GetRotationWithOverride(layout, element), (IGameObject)(object)Splatoon.BasePlayer);
				}
			}
			else if (element.refActorType == 2 && Svc.Targets.Target != null && Svc.Targets.Target.IsBattleNpc() && LayoutUtils.CheckCharacterAttributes(element, Svc.Targets.Target, ignoreVisibility: true))
			{
				if (layout == null || !layout.UseDistanceLimit || LayoutUtils.CheckDistanceCondition(layout, Svc.Targets.Target.GetPositionXZY()))
				{
					result = true;
					if (element.includeHitbox)
					{
						num += Svc.Targets.Target.HitboxRadius;
					}
					if (element.type == 1)
					{
						DrawCircle(layout, element, Svc.Targets.Target.GetPositionXZY().X, Svc.Targets.Target.GetPositionXZY().Y, Svc.Targets.Target.GetPositionXZY().Z, num, element.includeRotation ? Svc.Targets.Target.GetRotationWithOverride(layout, element) : 0f, Svc.Targets.Target);
					}
					else if (element.type == 3)
					{
						if (element.FaceMe)
						{
							List<Vector3> facePositions = Utils.GetFacePositions(layout, Svc.Targets.Target, element.faceplayer);
							if (facePositions != null)
							{
								foreach (Vector3 item2 in facePositions)
								{
									float angle = ((float)((!element.FaceInvert) ? 180 : 0) - MathHelper.GetRelativeAngle(Svc.Targets.Target.Position.ToVector2(), item2.ToVector2())).DegreesToRadians();
									AddRotatedLine(layout, element.FaceInvert ? item2.SwapYZ() : Svc.Targets.Target.GetPositionXZY(), angle, element, num, Svc.Targets.Target.HitboxRadius, Svc.Targets.Target);
								}
							}
						}
						else
						{
							float rotationWithOverride = Svc.Targets.Target.GetRotationWithOverride(layout, element);
							AddRotatedLine(layout, Svc.Targets.Target.GetPositionXZY(), rotationWithOverride, element, num, Svc.Targets.Target.HitboxRadius, Svc.Targets.Target);
						}
					}
					else if (element.type == 4)
					{
						if (element.FaceMe)
						{
							List<Vector3> facePositions2 = Utils.GetFacePositions(layout, Svc.Targets.Target, element.faceplayer);
							if (facePositions2 != null)
							{
								foreach (Vector3 item3 in facePositions2)
								{
									float baseAngle = ((float)((!element.FaceInvert) ? 180 : 0) - MathHelper.GetRelativeAngle(Svc.Targets.Target.Position.ToVector2(), item3.ToVector2())).DegreesToRadians();
									DrawCone(layout, element, element.FaceInvert ? item3.SwapYZ() : Svc.Targets.Target.GetPositionXZY(), num, baseAngle, Svc.Targets.Target);
								}
							}
						}
						else
						{
							float rotationWithOverride2 = Svc.Targets.Target.GetRotationWithOverride(layout, element);
							DrawCone(layout, element, Svc.Targets.Target.GetPositionXZY(), num, rotationWithOverride2, Svc.Targets.Target);
						}
					}
				}
			}
			else if (element.refActorType == 0)
			{
				List<IGameObject> objectList = new List<IGameObject>();
				foreach (IGameObject item4 in (IEnumerable<IGameObject>)Svc.Objects)
				{
					bool isTargetable = ((GameObject)item4.Struct()).GetIsTargetable();
					if (LayoutUtils.IsAttributeMatches(element, item4) && CommonRenderUtils.IsElementObjectMatches(layout, element, isTargetable, item4) && (layout == null || !layout.UseDistanceLimit || LayoutUtils.CheckDistanceCondition(layout, item4.GetPositionXZY())))
					{
						result = true;
						objectList.Add(item4);
					}
				}
				CommonRenderUtils.HandleEnumeration(element, ref objectList);
				foreach (IGameObject item5 in objectList)
				{
					foreach (IGameObject item6 in Utils.AlterTargetIfNeeded(element, item5))
					{
						float num2 = num;
						if (element.includeHitbox)
						{
							num2 += item6.HitboxRadius;
						}
						if (element.type == 1)
						{
							DrawCircle(layout, element, item6.GetPositionXZY().X, item6.GetPositionXZY().Y, item6.GetPositionXZY().Z, num2, element.includeRotation ? item6.GetRotationWithOverride(layout, element) : 0f, item6);
						}
						else if (element.type == 3)
						{
							if (element.FaceMe)
							{
								List<Vector3> facePositions3 = Utils.GetFacePositions(layout, item6, element.faceplayer);
								if (facePositions3 == null)
								{
									continue;
								}
								foreach (Vector3 item7 in facePositions3)
								{
									float angle2 = ((float)((!element.FaceInvert) ? 180 : 0) - MathHelper.GetRelativeAngle(item6.Position.ToVector2(), item7.ToVector2())).DegreesToRadians();
									AddRotatedLine(layout, element.FaceInvert ? item7.SwapYZ() : item6.GetPositionXZY(), angle2, element, num2, item6.HitboxRadius, item6);
								}
							}
							else
							{
								float rotationWithOverride3 = item6.GetRotationWithOverride(layout, element);
								AddRotatedLine(layout, item6.GetPositionXZY(), rotationWithOverride3, element, num2, item6.HitboxRadius, item6);
							}
						}
						else
						{
							if (element.type != 4)
							{
								continue;
							}
							if (element.FaceMe)
							{
								List<Vector3> facePositions4 = Utils.GetFacePositions(layout, item6, element.faceplayer);
								if (facePositions4 == null)
								{
									continue;
								}
								foreach (Vector3 item8 in facePositions4)
								{
									float baseAngle2 = ((float)((!element.FaceInvert) ? 180 : 0) - MathHelper.GetRelativeAngle(item6.Position.ToVector2(), item8.ToVector2())).DegreesToRadians();
									DrawCone(layout, element, element.FaceInvert ? item8.SwapYZ() : item6.GetPositionXZY(), num2, baseAngle2, item6);
								}
							}
							else
							{
								float rotationWithOverride4 = item6.GetRotationWithOverride(layout, element);
								DrawCone(layout, element, item6.GetPositionXZY(), num2, rotationWithOverride4, item6);
							}
						}
					}
				}
			}
		}
		else if (element.type == 2)
		{
			foreach (CommonRenderUtils.RefOffCoords item9 in CommonRenderUtils.ProcessLineAtFixedCoords(element, layout))
			{
				if ((layout == null || !layout.UseDistanceLimit || LayoutUtils.CheckDistanceToLineCondition(layout, new Vector3(item9.refX, item9.refY, item9.refZ), new Vector3(item9.refX, item9.refY, item9.refZ))) && (LayoutUtils.ShouldDraw(item9.refX, Utils.GetPlayerPositionXZY().X, item9.refY, Utils.GetPlayerPositionXZY().Y) || LayoutUtils.ShouldDraw(item9.offX, Utils.GetPlayerPositionXZY().X, item9.offY, Utils.GetPlayerPositionXZY().Y)))
				{
					result = true;
					if (element.EnablePointerLine && element.radius == 0f)
					{
						AddPointerLine(new Vector3(item9.refX, item9.refY, item9.refZ), new Vector3(item9.offX, item9.offY, item9.offZ), element.PointerLineStyle.GetStyleCombinedWithUserOverrides(element));
					}
					else
					{
						AddLine(new Vector3(item9.refX, item9.refZ, item9.refY), new Vector3(item9.offX, item9.offZ, item9.offY), element.radius, element.GetDisplayStyleWithOverride(), element.LineEndA, element.LineEndB);
					}
				}
			}
		}
		else if (element.type == 5)
		{
			foreach (CommonRenderUtils.RefCoords item10 in CommonRenderUtils.ProcessFixedPositionShape(element, layout))
			{
				if (element.FaceMe)
				{
					List<Vector3> facePositions5 = Utils.GetFacePositions(layout, null, element.faceplayer);
					if (facePositions5 == null)
					{
						continue;
					}
					foreach (Vector3 item11 in facePositions5)
					{
						float baseAngle3 = ((float)((!element.FaceInvert) ? 180 : 0) - MathHelper.GetRelativeAngle(new Vector2(item10.refX + element.offX, item10.refY + element.offY), item11.ToVector2())).DegreesToRadians();
						Vector3 vector = new Vector3(item10.refX + element.offX, item10.refY + element.offY, item10.refZ + element.offZ);
						result = true;
						DrawCone(layout, element, element.FaceInvert ? item11.SwapYZ() : vector, num, baseAngle3);
					}
				}
				else
				{
					float baseAngle4 = 0f;
					Vector3 origin = new Vector3(item10.refX + element.offX, item10.refY + element.offY, item10.refZ + element.offZ);
					result = true;
					DrawCone(layout, element, origin, num, baseAngle4);
				}
			}
		}
		return result;
	}

	internal override void AddLine(float ax, float ay, float az, float bx, float by, float bz, float thickness, uint color, LineEnd startStyle = LineEnd.None, LineEnd endStyle = LineEnd.None)
	{
		DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectLine("", ax, ay, az, bx, by, bz, thickness, color, startStyle, endStyle));
	}

	internal void AddLine(Vector3 start, Vector3 stop, float radius, DisplayStyle style, LineEnd startStyle = LineEnd.None, LineEnd endStyle = LineEnd.None)
	{
		DisplayObjects.Add(new DirectX11DisplayObjects.DisplayObjectLine("", start, stop, radius, style, startStyle, endStyle));
	}

	internal override void AddPointerLine(Vector3 start, Vector3 end, PointerLineStyle style)
	{
		foreach (Utils.PointerLineSegment item in Utils.PreparePointerLine(start.SwapYZ(), end.SwapYZ(), style))
		{
			AddLine(item.Start.X, item.Start.Z, item.Start.Y, item.End.X, item.End.Z, item.End.Y, item.Thickness, item.Color);
		}
	}
}
