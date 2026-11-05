---
summary: Creates a URL object that can fetch web pages with GET, POST and HEAD requests.
syntax:
  - "%url([address])"
categories: [Misc, System]
related: ["%sqldb", "%json", "%htmlencode", "%htmldecode"]
---

`%url` returns an object that stands for a web address. You set its parts, add query or form data, send a request and
read the answer. Use it to fetch a web page or a JSON file from a script, or to post a form.

## Parameters

| Parameter | Description |
|---|---|
| `address` | Optional. The starting address, such as `http://www.server.com/page.php?arg=value`. Its parts and query values fill in the properties. |

## Details

- The request is sent when you call `Get`, `Post`, `Header` or `Download`, and the script waits for the answer. A request that
  fails shows an error and returns an empty string.
- Keep the object in a variable: `u = %url("www.server.com")`. Read properties with `@u.Name`, set them with `u.Name = value`, and
  call methods with `#CALL @u.Get` or by using them in an expression.

**Parts of the address:** `Host`, `Port`, `Protocol` (usually `http`), `Path`, `Filename`, `Anchor`, `Username`, `Password` and `URL`
(the whole address). Changing a part changes `URL`, and the reverse.

**Query and form data:**

| Property | Meaning |
|---|---|
| `ParamStr` | The query string, such as `a=1&b=two%20words`. |
| `Params` | The query values, by name or position: `@u.Params("arg")`, `@u.Params(1)` (positions count from 1). Assign to change one: `u.Params("page") = 2`. |
| `PostParamStr` | The form data sent by `Post`. |
| `PostParams` | The form values, used like `Params`: `u.PostParams("name") = zugg`. |

`@u.Params.arg` and `u.PostParams.name = zugg` work too.

**The answer:** `ResponseCode`, `ResponseText`, `ContentType`, `ContentLength`, `ContentExpires`, `ContentModified`, `ContentLanguage` and `Location`
(a redirect's target). `ContentData` gives the date of the response, as in cMUD.

**Proxy:** `ProxyHost`, `ProxyPort`, `ProxyUsername`, `ProxyPassword`.

**Methods:**

- `Get` sends a GET request and returns the page.
- `Post` sends `PostParams` as a form and returns the page.
- `Header` sends a HEAD request and returns the response headers.
- `Browse` opens the address in your web browser.
- `Download(file [, post])` saves the answer to a file in azMUD's data directory. Use `1` for `post` to send a POST. It returns `1` when the file
  was saved.

## Examples

```
u = %url("www.server.com")
u.PostParams("name") = zugg
u.PostParams("key") = value
s = @u.Post
```
Posts `name=zugg&key=value` to the server and keeps the page that comes back in `s`.

```
u = %url("http://www.whatever.com/script.php?arg=value")
#SHOW @u.Params("arg")
```
Shows `value`.

```
#SHOW @u.ResponseCode
```
Shows the status of the last request, for example `200`.

## Differences from cMUD

- cMUD offers `%url` only in CMUDPro. azMUD has no such limit.
- `Download` saves only inside azMUD's data directory.
