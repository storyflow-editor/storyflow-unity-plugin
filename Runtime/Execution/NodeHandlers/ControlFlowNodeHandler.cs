using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using StoryFlow.Data;
using UnityEngine;

namespace StoryFlow.Execution.NodeHandlers
{
    /// <summary>
    /// Handles Start, End, RunScript, RunFlow, and EntryFlow nodes.
    /// </summary>
    public static class ControlFlowNodeHandler
    {
        // =====================================================================
        // Start
        // =====================================================================

        public static void HandleStart(StoryFlowComponent component, StoryFlowNode node)
        {
            if (component.GetContext().CurrentScript.GetEdgesFromSource(node.Id).Count == 0)
            {
                component.BroadcastError("Start node is not connected");
                return;
            }
            component.ProcessNextNodeFromSource(node.Id);
        }

        // =====================================================================
        // End
        // =====================================================================

        public static void HandleEnd(StoryFlowComponent component, StoryFlowNode node)
        {
            var context = component.GetContext();

            // Pop flow call stack for depth tracking; check if the flow is an exit route
            string exitFlowId = null;
            if (context.FlowStackDepth > 0)
            {
                // Before popping, peek to get the flow id and check if it's an exit flow
                var flowFrame = context.PeekFlowFrame();
                if (flowFrame != null)
                {
                    // Check if this flow is an exit flow by looking up its definition
                    bool isExitFlow = false;
                    if (context.CurrentScript?.Flows != null)
                    {
                        foreach (var flow in context.CurrentScript.Flows)
                        {
                            if (flow.Id == flowFrame.FlowId)
                            {
                                isExitFlow = flow.IsExit;
                                break;
                            }
                        }
                    }

                    if (isExitFlow && context.CallStackDepth > 0)
                    {
                        exitFlowId = flowFrame.FlowId;
                    }
                }

                context.PopFlowFrame();
            }

            // An exit flow whose route is not connected on the Run Script does not return: the walk
            // ends here and the called script stays current (HTML end handler)
            if (exitFlowId != null)
            {
                var caller = context.PeekCallFrame();
                StoryFlowScriptAsset callerScript = null;
                if (caller.Script == null || !caller.Script.TryGetTarget(out callerScript))
                    callerScript = component.GetProject()?.GetScriptByPath(caller.ScriptPath);
                if (callerScript?.FindEdgeBySourceHandle(StoryFlowHandles.SourceExit(caller.ReturnNodeId, exitFlowId)) == null)
                    return;
            }

            // Check script call stack
            if (context.CallStackDepth > 0)
            {
                // Gather output variable values BEFORE popping (still in called script)
                var outputValues = new Dictionary<string, StoryFlowVariant>();
                foreach (var kvp in context.LocalVariables)
                {
                    var variable = kvp.Value;
                    if (variable.IsOutput)
                    {
                        // Preserve the actual callee declaration across the return boundary.
                        // A stale caller pin must not turn a String declaration into Data.
                        outputValues[variable.Name] = DataBoundaryMatches(variable, variable.Value)
                            ? new StoryFlowVariant(variable.Value) : null;
                    }
                }

                var scriptPath = context.CurrentScript != null ? context.CurrentScript.ScriptPath : "";

                // Pop call frame - restores previous script and local variables
                var callFrame = context.PopCallFrame();
                if (callFrame == null)
                {
                    Debug.LogError("[StoryFlow] Failed to pop call stack.");
                    context.IsExecuting = false;
                    context.ShouldPause = true;
                    return;
                }

                RestoreCallerScript(component, context, callFrame);

                // Store outputs on the RunScript node in the calling script
                if (!string.IsNullOrEmpty(callFrame.ReturnNodeId) && outputValues.Count > 0)
                {
                    var runtimeState = context.GetNodeRuntimeState(callFrame.ReturnNodeId);
                    foreach (var kvp in outputValues)
                    {
                        runtimeState.OutputValues[kvp.Key] = kvp.Value;
                    }
                }

                component.Trace($"SCRIPT RETURN \"{scriptPath}\"");
                component.NotifyScriptEnded(scriptPath);

                // Continue from the return node's output edge
                if (!string.IsNullOrEmpty(callFrame.ReturnNodeId))
                {
                    // Check for exit flow handle first
                    if (!string.IsNullOrEmpty(exitFlowId))
                    {
                        var exitHandle = StoryFlowHandles.SourceExit(callFrame.ReturnNodeId, exitFlowId);
                        var exitEdge = context.CurrentScript.FindEdgeBySourceHandle(exitHandle);
                        if (exitEdge != null)
                        {
                            component.ProcessNextNode(exitHandle);
                            return;
                        }
                    }

                    // Default output edge. With nothing connected to the Run Script, ProcessNextNode
                    // continues the ForEach loop whose body ends on it
                    component.ProcessNextNode(StoryFlowHandles.Source(callFrame.ReturnNodeId, "output"));
                }
            }
            else
            {
                // End in the startup script finishes the dialogue, inside a flow or not
                component.StopDialogue();
            }
        }

        /// <summary>
        /// Ends the called script the walk is in where it ran out of connections, as if nothing were connected after its
        /// Run Script: no outputs are passed back and the Run Script's output is not followed.
        /// </summary>
        internal static void EndCalledScript(StoryFlowComponent component, StoryFlowExecutionContext context)
        {
            var scriptPath = context.CurrentScript != null ? context.CurrentScript.ScriptPath : "";
            var callFrame = context.PopCallFrame();
            if (callFrame == null) return;
            RestoreCallerScript(component, context, callFrame);
            component.Trace($"SCRIPT RETURN \"{scriptPath}\"");
            component.NotifyScriptEnded(scriptPath);
        }

        /// <summary>Makes the script of a popped call frame current again.</summary>
        private static void RestoreCallerScript(StoryFlowComponent component, StoryFlowExecutionContext context, CallFrame callFrame)
        {
            if (callFrame.Script != null && callFrame.Script.TryGetTarget(out var previousScript))
            {
                context.CurrentScript = previousScript;
                previousScript.BuildIndices();
            }
            else
            {
                // Fallback: try to get it from the project
                var project = component.GetProject();
                if (project != null && !string.IsNullOrEmpty(callFrame.ScriptPath))
                {
                    var restored = project.GetScriptByPath(callFrame.ScriptPath);
                    if (restored != null)
                    {
                        context.CurrentScript = restored;
                        restored.BuildIndices();
                    }
                }
            }
        }

        // =====================================================================
        // RunScript
        // =====================================================================

        public static void HandleRunScript(StoryFlowComponent component, StoryFlowNode node)
        {
            var context = component.GetContext();
            var project = component.GetProject();

            // Get the target script path
            var scriptId = node.GetData("script");
            if (string.IsNullOrEmpty(scriptId))
            {
                scriptId = node.GetData("value");
            }

            if (string.IsNullOrEmpty(scriptId))
            {
                Debug.LogWarning($"[StoryFlow] RunScript node {node.Id} has no script selected.");
                component.EndLoopBody();
                return;
            }

            if (project == null)
            {
                Debug.LogError("[StoryFlow] No project loaded for RunScript.");
                return;
            }

            var targetScript = project.GetScriptByPath(scriptId);
            if (targetScript == null)
            {
                Debug.LogError($"[StoryFlow] Script not found: {scriptId}");
                component.BroadcastError($"Script not found: {scriptId}");
                return;
            }

            // Check call stack depth
            if (context.CallStackDepth >= context.ScriptNestingLimit)
            {
                Debug.LogError($"[StoryFlow] Call stack overflow: max depth {context.ScriptNestingLimit} exceeded.");
                component.BroadcastError($"Call stack overflow: maximum script nesting of {context.ScriptNestingLimit} exceeded.");
                return;
            }

            // A called script whose Start leads nowhere is refused before it becomes the current script, as a
            // missing one is, so the walk ends in this script and the line it started from is shown again
            var startNode = targetScript.GetNode(targetScript.StartNodeId);
            if (startNode != null && targetScript.GetEdgesFromSource(startNode.Id).Count == 0)
            {
                component.BroadcastError("Script's Start node is not connected");
                return;
            }
            var startEdge = startNode != null ? targetScript.FindEdgeBySourceHandle(StoryFlowHandles.Source(startNode.Id, "")) : null;
            if (startEdge != null && targetScript.GetNode(startEdge.Target) == null)
            {
                component.BroadcastError($"Target node not found: {startEdge.Target}");
                return;
            }

            // Evaluate input parameters while still in calling script's context
            var paramValues = new Dictionary<string, StoryFlowVariant>();
            var scriptInterfaceJson = node.GetData("scriptInterface");
            if (!string.IsNullOrEmpty(scriptInterfaceJson))
            {
                try
                {
                    var si = JObject.Parse(scriptInterfaceJson);
                    var parameters = si["parameters"] as JArray;
                    if (parameters != null)
                    {
                        foreach (var param in parameters)
                        {
                            var paramId = param.Value<string>("id") ?? "";
                            var paramType = param.Value<string>("type") ?? "";
                            var isArray = param.Value<bool?>("isArray") ?? false;

                            StoryFlowVariant value;
                            if (isArray)
                            {
                                var handleSuffix = paramType + "-array-param-" + paramId;
                                value = StoryFlowEvaluator.EvaluateTypedArray(context, node.Id, handleSuffix, paramType);
                                // An unwired array parameter passes an empty array (HTML getArrayInput)
                                if (value == null && StoryFlowWireTypes.TryParseWireType(paramType, out var elementType))
                                    value = new StoryFlowVariant { Type = elementType, ArrayValue = new List<StoryFlowVariant>() };
                            }
                            else
                            {
                                // A map pin bakes its key and value types into the handle
                                // (target-<rs>-map-<k>-<v>-param-<id>), as the editor draws it
                                var typeSegment = paramType == "map"
                                    ? "map-" + (param.Value<string>("keyType") ?? "string") + "-" + (param.Value<string>("valueType") ?? "string")
                                    : paramType;
                                var handleSuffix = typeSegment + "-param-" + paramId;
                                value = StoryFlowEvaluator.EvaluateTyped(context, node.Id, handleSuffix, paramType);
                            }

                            if (value != null)
                            {
                                paramValues[paramId] = value;
                            }
                        }
                    }
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[StoryFlow] Failed to parse scriptInterface for node {node.Id}: {e.Message}");
                }
            }

            // Push call frame (saves current state)
            if (!context.PushCallFrame(node.Id))
            {
                return; // Stack overflow already logged
            }

            // Switch to the new script
            context.CurrentScript = targetScript;
            targetScript.BuildIndices();

            // Deep copy the new script's local variables
            var newLocals = new Dictionary<string, StoryFlowVariable>();
            if (targetScript.Variables != null)
            {
                foreach (var kvp in targetScript.Variables)
                {
                    var copy = new StoryFlowVariable(kvp.Value);
                    // Re-hydrate array from DefaultValueJson if ArrayValue was lost
                    // (e.g. after Unity serialization round-trip, since ArrayValue is [NonSerialized])
                    if (copy.IsArray && copy.Value.ArrayValue == null && !string.IsNullOrEmpty(copy.DefaultValueJson))
                    {
                        copy.Value = StoryFlowVariant.DeserializeArrayFromJson(copy.Type, copy.DefaultValueJson);
                    }
                    // Same for maps (MapValue is [NonSerialized] too)
                    if (copy.Type == StoryFlowVariableType.Map && copy.Value.MapValue == null && !string.IsNullOrEmpty(copy.DefaultValueJson))
                    {
                        copy.Value = StoryFlowVariant.DeserializeMapFromJson(copy.KeyType, copy.ValueType, copy.DefaultValueJson);
                    }
                    newLocals[kvp.Key] = copy;
                }
            }

            // Apply input parameters by matching scriptInterface param names to variable names.
            // ScriptInterface param IDs differ from variable IDs, so we match by name.
            // Build a name→paramId lookup from the scriptInterface
            var paramNameToValue = new Dictionary<string, StoryFlowVariant>();
            if (!string.IsNullOrEmpty(scriptInterfaceJson))
            {
                try
                {
                    var si2 = JObject.Parse(scriptInterfaceJson);
                    var params2 = si2["parameters"] as JArray;
                    if (params2 != null)
                    {
                        foreach (var p in params2)
                        {
                            var pId = p.Value<string>("id") ?? "";
                            var pName = p.Value<string>("name") ?? "";
                            if (!string.IsNullOrEmpty(pName) && paramValues.ContainsKey(pId))
                            {
                                paramNameToValue[pName] = paramValues[pId];
                            }
                        }
                    }
                }
                catch { /* already logged above */ }
            }

            foreach (var kvp in paramNameToValue)
            {
                foreach (var localKvp in newLocals)
                {
                    var localVar = localKvp.Value;
                    if (localVar.IsInput && localVar.Name == kvp.Key)
                    {
                        if (DataBoundaryMatches(localVar, kvp.Value))
                            localVar.Value = new StoryFlowVariant(kvp.Value);
                        break;
                    }
                }
            }

            // Replace context's local variables with the new script's
            context.LocalVariables.Clear();
            foreach (var kvp in newLocals)
            {
                context.LocalVariables[kvp.Key] = kvp.Value;
            }
            context.InvalidateLocalNameIndex();

            // Clear node runtime states since we're in a new script
            context.ClearNodeRuntimeStates();

            component.Trace($"SCRIPT CALL \"{scriptId}\"");
            // The path the script has now, which an old path the node names leads to, as its OnScriptEnded names it
            component.NotifyScriptStarted(targetScript.ScriptPath);

            // Process the start node
            if (startNode != null)
            {
                context.NextNode = startNode;
            }
            else
            {
                Debug.LogError($"[StoryFlow] Start node not found in script: {scriptId}");
            }
        }

        private static bool DataBoundaryMatches(StoryFlowVariable declaration, StoryFlowVariant value)
        {
            if (declaration.Type != StoryFlowVariableType.DataAsset && value?.Type != StoryFlowVariableType.DataAsset)
                return true;
            if (value == null || value.Type != declaration.Type || declaration.IsArray != (value.ArrayValue != null))
                return false;
            if (value.ArrayValue != null)
                foreach (var element in value.ArrayValue)
                    if (element == null || element.Type != StoryFlowVariableType.DataAsset || element.ArrayValue != null)
                        return false;
            return true;
        }

        // =====================================================================
        // RunFlow
        // =====================================================================

        public static void HandleRunFlow(StoryFlowComponent component, StoryFlowNode node)
        {
            var context = component.GetContext();

            var flowId = node.GetData("flowId");
            if (string.IsNullOrEmpty(flowId))
            {
                Debug.LogWarning($"[StoryFlow] RunFlow node {node.Id} has no flowId.");
                component.EndLoopBody();
                return;
            }

            // Check flow stack depth
            if (context.FlowStackDepth >= StoryFlowExecutionContext.MaxFlowDepth)
            {
                Debug.LogError($"[StoryFlow] Flow stack overflow: max depth {StoryFlowExecutionContext.MaxFlowDepth} exceeded.");
                component.BroadcastError("Flow stack overflow: too many nested flow calls.");
                return;
            }

            // Push flow frame for depth tracking
            if (!context.PushFlowFrame(flowId))
            {
                return; // Stack overflow already logged
            }

            // Special case: flowId == "start" means process the start node
            if (flowId == "start")
            {
                var startNode = context.CurrentScript.GetNode(context.CurrentScript.StartNodeId);
                if (startNode != null)
                {
                    context.NextNode = startNode;
                }
                return;
            }

            // Check if this is an exit flow — if so, immediately trigger End processing
            if (context.CurrentScript.Flows != null)
            {
                foreach (var flow in context.CurrentScript.Flows)
                {
                    if (flow.Id == flowId && flow.IsExit)
                    {
                        // Exit flows immediately trigger end processing
                        HandleEnd(component, node);
                        return;
                    }
                }
            }

            // Find the EntryFlow node matching the flowId
            if (context.CurrentScript.Flows != null)
            {
                foreach (var flow in context.CurrentScript.Flows)
                {
                    if (flow.Id == flowId && !string.IsNullOrEmpty(flow.EntryNodeId))
                    {
                        var entryNode = context.CurrentScript.GetNode(flow.EntryNodeId);
                        if (entryNode != null)
                        {
                            context.NextNode = entryNode;
                            return;
                        }
                    }
                }
            }

            // Fallback: search all nodes for an EntryFlow node with matching flowId in data
            if (context.CurrentScript.Nodes != null)
            {
                foreach (var kvp in context.CurrentScript.Nodes)
                {
                    var n = kvp.Value;
                    if (n.Type == StoryFlowNodeType.EntryFlow && n.GetData("flowId") == flowId)
                    {
                        context.NextNode = n;
                        return;
                    }
                }
            }

            // No such flow: an error, and no frame is left behind (HTML pushes after validation)
            context.PopFlowFrame();
            var flowName = flowId;
            if (context.CurrentScript.Flows != null)
                foreach (var flow in context.CurrentScript.Flows)
                    if (flow.Id == flowId && !string.IsNullOrEmpty(flow.Name)) flowName = flow.Name;
            component.BroadcastError($"Flow \"{flowName}\" not found");
        }

        // =====================================================================
        // EntryFlow
        // =====================================================================

        public static void HandleEntryFlow(StoryFlowComponent component, StoryFlowNode node)
        {
            component.ProcessNextNodeFromSource(node.Id);
        }
    }
}
