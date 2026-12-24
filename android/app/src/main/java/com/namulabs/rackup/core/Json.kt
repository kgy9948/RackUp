// org.json 을 편하게: 없거나 null 이면 빈 값
package com.namulabs.rackup.core

import org.json.JSONArray
import org.json.JSONObject

fun JSONObject.str(k: String) = if (isNull(k)) "" else optString(k, "")
fun JSONObject.strOrNull(k: String) = if (isNull(k)) null else optString(k, "")
fun JSONObject.long(k: String) = if (isNull(k)) 0L else optLong(k, 0)
fun JSONObject.int(k: String) = if (isNull(k)) 0 else optInt(k, 0)
fun JSONObject.dbl(k: String) = if (isNull(k)) 0.0 else optDouble(k, 0.0)
fun JSONObject.dblOrNull(k: String) = if (isNull(k)) null else optDouble(k).takeIf { !it.isNaN() }
fun JSONObject.yes(k: String) = !isNull(k) && optBoolean(k, false)
fun JSONObject.objs(k: String) = optJSONArray(k).objs()
fun JSONObject.strs(k: String) = optJSONArray(k).strs()
fun JSONArray?.objs(): List<JSONObject> = if (this == null) emptyList() else (0 until length()).mapNotNull { optJSONObject(it) }
fun JSONArray?.strs(): List<String> = if (this == null) emptyList() else (0 until length()).mapNotNull { if (isNull(it)) null else optString(it) }
fun JSONArray?.nums(): List<Double?> = if (this == null) emptyList() else (0 until length()).map { if (isNull(it)) null else optDouble(it).takeIf { d -> !d.isNaN() } }
fun obj(vararg kv: Pair<String, Any?>) = JSONObject().apply { kv.forEach { (k, v) -> put(k, if (v is List<*>) JSONArray(v) else v) } }
