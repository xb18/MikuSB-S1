using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace S1Admin;

/// <summary>
/// 第 591 节：把「工具\bp」下的客户端补丁脚本内嵌进 DLL。
/// 背景：BossPvpFix / MikuEval 靠 dofile 外部 lua 工作，而 dofile 在客户端进程里
/// 执行、失败被 pcall 静默吞掉。只替换 MikuGameServer.dll 的升级方式、或包目录带
/// 中文路径时，这些脚本找不到就整批失效，症状是「精神拟境角色被锁定 / boss 词条空白 /
/// 测评次数 999/4 / 武器等阶恒 1」，而服务端日志干干净净。
/// 做法：登录时（推补丁前）把内嵌内容落地到 %LOCALAPPDATA%\MikuSB\bp（纯 ASCII 路径），
/// 有 _ver.txt 版本戳校验，内容变了就整体重写；D:\DSH\.tools 存在时仍优先用它，
/// 不影响本机开发调试。
/// 注意：本文件由 release/gen_bpscripts.py 生成，手改会在下次生成时被覆盖。
/// </summary>
internal static class BpScripts
{
	private static readonly object Gate = new object();

	private static readonly Dictionary<string, string> Payloads = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		{ "bppvp.lua",
			
			"H4sIAH-RCmsC_4VVXU_bWBB9z6-4L5ViRJyarnhAYh9oBUWi6qpI3YcoqkxiwItrp7aTbl-qFEpDIOGjTSmFLF9LC7QspexuN4Wk_JeSe-088R"
			+ "d2rq_jGDfblUCxPXPPzJwzcycSQSOpVCbFK2nxojrTyBXx6YmVn7moFrqudnVHBCHS1X1RzYciEWQdHCCh-2pU6BaQPTt5UV21jr9Yb9bJ3Abe"
			+ "njrPFuzd53b-GP9zbG-_x8VNq7R3ni1-zZbgD57ts5y1-tT1Ke-RcrZe-5P8PWd_eGofHuHay0auAAcbpScQnMbDuWd4J1evlcnMCnn1qZHN1y"
			+ "vF-smz8-ykY57fsEobqE8zjJ8yqSFtTE7w18elxMR1UU8OGkNaYiKcgEcO2WclvLYOwcnKh44OCIAPV-E0XtskyzmyNdPRAaWT8gEuH-HCcqN0"
			+ "SOFHAFdSTV2WDF4BLCHaFb0GTEBykAYg4coUPipdVNcYPFJlBZF80d7as3ZOwAXiuJmSfLZ--sY-ew0V4oV3uDANz_VKtl55h3M18vLIWvuLzL"
			+ "9BumSmdZUCQRDr9Dcap_TZhR8VFUOCPJ1fVP-8Ua-uUp5rL2gIYJ-U8zhbBcbt3bd4YYksLEIekDAkYVWXGysbjeyp_WUJ4uIvcwCNZ_eohI6o"
			+ "jqAgHBAD4tcrJ4AHklnz-_jwEyiFF-eBfmCQIUGQpggLb_HOcmPrBFfekso0mc-TV7tO_8y47cJaJW-9hIrnAAGQ65UX-OM62a2hrmvRrh8Qnn"
			+ "1PCkBWEcpuPDnD00U8_wwvHJPDOThGI4VAAVFBQ7cHUC-KxW70RG8M34zypqYpRtRtYG0sHm86jqbVhClrKoKvYYMLIeR-h-OyxmspSQ0DWCdg"
			+ "ifE4tcujYDTHJRWeERrteajLphTWDD4pwm8sduVmz5VbPVeGwRvxPJxD8Th9MDUDekSlUegre-ET46IeFq5ynIuWUDRDCtM3SU2G6D8l7-vSJv"
			+ "KT5vHCCLnMIVCHBiTzelofklUpnRpUk9KviA4sNPPiEp3RQO0JRRL1YUUzb8q_iDAMLRr6gYZ7A3y_pt8Xqatn0HR5DGy6-HBMMsP3HIJGbskT"
			+ "6b7UbTB5VJmPUlK4n0O9VA1THFEkYENUk8xAUVxbMxnX3M9_W8LjXhbWI7-dE_NxzFTSWEyXDFPTJYBsFvHtKZYuZRvRkoz2JXXSgeP-w4XSd1"
			+ "fS_8frZ9FMjPt86Mw7ipLCJFx1MNgP0rIOU1uZBRlBM_v36cbzffzHIqOzHd93pAe014BFU09LLXJBNxfuW4o9CpmaqtCJMgJwl5RG0mM8hEin"
			+ "MqKS9oN0IoE1KaShCgxRU5I6jd4KmhG-EwyhFhwEywju16ZQ97UM6ASgHg_jmjbBxGnK055XhwOP1cujs4XgHkWBCz84ArJqmKKiOLug1f59rP"
			+ "39m8PX1n0cbclWW2u6-z24XVy_ACXNW5zd06w6gO7j3ZroSU9V_wHnA_MPODsm53MgAzA1o4cNSRntRM7CY3x6y8SbASZIijYrCPK9xYkiPzr7"
			+ "LKxqDiQlboJjkvnS9cmxjaCn6X6uzOKjj9D3sGfIwRbJ7nqqs46nt9rrU1j35NU-KV_e37BOPthTNftshRxv4dlNu1Zrc6_R7rnDMMP--8g_GU"
			+ "FlQEQw-1gFgLYqMKba-DZFcC9K6OZeX9-HAkPgyaKK92HGeJ7nfIOp0_tMSQaNzULoZ3fe2D5xR9FdLqOy2jwai7n00TGBaac5cv7JTEE4Jewb"
			+ "g8DQsaJ1_3SxI4HlwbkiaBODDIvWSDvcdffq5S65XJo_GoILQZEtj8d-BRiST13nRIh1rbPkIV8x-chpxt7A-g3MM0WmDUxpC5jaDSIs6pDLBV"
			+ "x_cDeF_gXqBDm9GQsAAA" },
		{ "bpweap.lua",
			
			"H4sIAH-RCmsC_61W608TWRT_zl9xs4nJVMtg2UUNWfaDwWCyEM2yu2TTNGTaTnHCMFNnpgW-GAQRkKdEBWUVUBFW5SG-UF7_i_ROp5_4F_ace-"
			+ "9Mp4X105KS9t7zPud3zrm1tSSZ7VWVrKznlOO90Xz98d5E_fn6C7WxWG39BVI43HDXXxR2xt2lkeO9sZraWlJ8-5bELtQT794g3XhSHBul0y_o"
			+ "wZ3jvSfF7YPiyjN3fJE-HzoamHD_Hijsv3c_jnubd7yNLbr_8Ghg0l1_RR-v0YUDUEg_vyrs3PNWZ4vrY6X5T6SJXMmbek4l50jsaGAQjRHyR1"
			+ "uL3KGlu1THlnO9nb38Zyf6bBqdumY7jc2andWV_sv9Lc3XWyVb1TNR0tES7WiOdlyPdrTCR82retRJXlcsJ9rBjUS4enp3uDS0RlCosV11GKck"
			+ "BIjPery34NNIaWSC9JFbTcTQdEK33hUfrHFN7d2arjMeVPS72udIfSA5UfiyCGzu_Ka3-YEuP_MOF-jUbvHJHbg5e5ZOLdLVcRH32bNQAffBl9"
			+ "LAEokRyIg7f1B8-ZXEIPNBPngCvc1X7tCw93GLdLBEyC2qw5Q4mmmIfLTmpUhFTsEZd2ygsLviHT6GMLzllcLOgPt22Z18XtyY4xbQCB1-X3qw"
			+ "AQUV8RPmKtb9EinsvKYbz-j0IHOWzrxhqeMOIsdF5AB-wrMNPN7yGpDBNqp251YBMe7EGFHiFxOETj8i3-7OEnf8kI5uASc7Of1ZVVLzEczyD0"
			+ "auJ6laPzBC6enj0u689_m9dzjC5R5u0fU59_ZsYedrgBk6-RBAB-5z75vOc9YglwviPha-B9wv_ASHRXd3GbHYcDRwuyF0xr4o7i5Cwsi5GKFf"
			+ "PpVm39PRTyQmyw1ot0Y3U4pOWq-1QMrj8ebGuub2q3WyY5q6XZfMZvPQYWZXIiH42q41_3rlL8Z6OqiBU7BmckYKq0pAXrIjNYSIe5DWTNnMqo"
			+ "YEZqOgSkkkkK5lgOjcUA34TUimsdfSHFUybTmtwHc8fuZq45m2xjPtwE1kGeRIIoE_HNN2LM1AK3jkBzl1Q7Gk2PlIRGhL6aatSnhSjXQN_rOk"
			+ "j624U2N06i6d3ia9lpJFKLNiiwFD6og79bw0O8rBwCsOIwIakL4b5H1AR_ahon4ZR1_CfCkcPHUnEYthDpJWk7kuGXKmGRmTQDMR28xZKUDqxA"
			+ "iduU9OzymfcQtM-fQSWHXnPpFcNq8gxunMJJ3e9Ib2Ebymng78rwvcdkcfEdPSuticJN7Ia-_rGx5NYedlcXWyNLTvfV5E96sql9GM9DUQlDJG"
			+ "uX5J1XYIGyPBVSpnwU0G65YxLdIJh1gUmi5tstxzJhZyU2UKJJBEAOTaOQIYBhijYqR5P-FJ5lmCqYDA4_UFoBH2h5yi5OhvWCAq8BpFdxwLJm"
			+ "IZXsQPBFxgF4iIsrdGXzlIHpVWFVXAGSX5cFyiMDw0LSJ4IS4D3cfpiz6QpKUq3YFRxiAZPECoIgAbTPpnKAFiPshJXmTCLxRwM53c6XyVbv8b"
			+ "XUCG_3SClxF4anwhC8KxDJ4p8AdTxRqnCidZxUndaDPTUo-ZFo3M_MQjDsN43FGSusqD8ilyxfoTfNURCQcyim6rwidQjtLJNq07dzmLa-TPHz"
			+ "EorG-FELvgMtxfzCPi1Ef1SSdqvgtWlA-j9RQ3mFFBqlCNdkVskizLkRDUFBTD_MhZJdVdTbUqqeiDxM85g90oDN2KbEQiYTkVQanELyX82oe3"
			+ "UzzO15OfZsEMmy0ElkCg6YRARQOgLCiARV2Gcp78DE8BphvJsUqg58kvpKFMbQhRuUrczcyjWKIsxfxBivCoGlMhUs5WLVgaSqW7gXY9uMjCWZ"
			+ "eCykSABnZRk1x-F6F7kUAEPAGmW6EuOkVJ8JSC9KF0KMLqtvTRGq6pxWpqyUYkaEXcovE46zQ1TSqxBVMdCsWePJA0q8uGskdh30cY5DuNbFPV"
			+ "ogxGLBuWYNNSemweIl-stpX6voyYyJHykGDI99fqt_tLhH7epveWvP19fG0ufHCnVrwXwzV-f9kOJA0iaeLNXeMXGONXutSqGgejT5DhUaKk1X"
			+ "QVl6g1TmtD6YHxD20IpmA-aZZ9QlTMcd8wSlRtmBO7hWv93lIRk6Y7yhqXI8Mfj8yf0EIwu5kBq3J6hVMTGmE-DsKPl2_3l4m7vQxpxZf6xCCU"
			+ "4mZOs1RSmv2Hrs9gTg3TCWkM0tjZIgvek6sEmYAemmy_qTcR8IGP4MZJhmD2iRToGEDZDpfxHQxNQ57TU6YeaKgm_r-1qq6OFTmtMa1w0nkXip"
			+ "chtB3sz3R_OcEne0YQoFGEOljn3fB2-Rd6jWAkwQ4AAA" },
		{ "bpbossinfo.lua",
			
			"H4sIAH-RCmsC_41WW28TRxR-96-YF6RdNd7YKcpDpDwUqIIlLlUTNw9WhNb2mqyyzFretQ0vKJcCceNcECBCSAAHQlpBYkQLJM6F_wKe3c1T_k"
			+ "LPXGyP7QSwFDsz58y5fd85M-EwSmaTtuOYOGNrVl4_3p89ujdP9mp-afZ4v9wX6esPR6Phvv7j_VIoHEb-27co2v9zb7T_LAr-mj7eX_HfH_ob"
			+ "z7y552R95utkmdy7S17dqx-serPLXyfng-prb-bOUeWD_0_Nf3KAehH1hoLqvLdWUZL5TEat78x7y4f-q9rXyWnqwnuxS56-AMujZvq64cZd03"
			+ "K0YcPKXDTdEcNxY7hgOmbSMhCp7pKlebL1uL63ga4YReTvPSDvDv2VP72Fzfrex-DDO4jIr63707sQC5m96z2sQlYskaf_eQsb6LxtWXrWMdLH"
			+ "-09FrGvr3tpnb-od2Tggi2_QOYg3BtUB-3C0XlvwlqtgNdg-rO_UyGI12Jyiea6_8UqbQaXszS6B9GhlKXi8CPvCW_D5Gdl5jS6ZjkvtnYO8kb"
			+ "9VIltLPNL6zmTw4ZO_OgfFYAZZJcjUivfvI6jEl_svECnfQT9SETlg5Jd2yewryI2a458v9yvM1vlxHV83hsft4m86NiwINPh0n2yXvXIJ0d0Y"
			+ "Ths3AYyKt_WyzSbP2Zvc7DC7jgiU_PNzsl0KXt4BIvlP9sjBI-_xR6_0BhL03lbQTyge065mDYzI0kJzG7gF7snuNJSEph6y7JRuoUtXh9AgSi"
			+ "QuDPReGL7Yq7m2bTm9yWy2kNUs-_rYmNAb-eX3oV9HmKoUJ4iFPJPHKde0MYJDiqOGEBL7cMS0NRvCUcBXD5zXx8ao3MyA0B03cIimlhko5kzX"
			+ "UGxHS-vwm0icuThw5vLAmWHQRpoG59DYGP3HtR03Z2LqhS75QkuN6zklGlFVYS1l2Y6h0JWB0yH6R8tIMf4uvhzPzrxM7Li6ZY3GlVZyo3HI7t"
			+ "qQJpnkibm3soYyGlfRbVowVwezELydawhOdCy0Gx7hAK0OyhluPodRRrccgyXDPIDX5GVzIn8uS6GggQwiN5c32s6wDX6kW59Jm6nYVhq2TokM"
			+ "tE6RwJlGvEqxB_DQOAAQYZGmg02rhXHT10QPwjfgaBZWltI0oDbiLg4MGe4V_QYASMNXxWkwak8gHafpaWGcrpqMwDdUWgfBVckv6nZVHBg23D"
			+ "9oFqZlureUs22ukAhFLHkNW78iTiialDUXUv4nElndTY0b6e-TTeGkFiEznqu8PyQMJf7CXNl-Vj-c82ubndNFzJFO4mbMmzHgrkIJrEr0ZOt2"
			+ "gsrcaWRDbRUjtItBX5N6n5sCkYQE02kNNsCirwVDNwSRUzFo8pxZlJh7Is_lWDmR2bGO-ki5g9K3u03473LeaJqT7Mu94ADWUjvw0HKgQSlzor"
			+ "AIQiroKPF3WqkAp6Kt9mAGTqg_0zvbpO8PtENBaocO1uc6uC4mYyNu6FFK4BZl1xFcQt7iIvn0nmwtk9W_4e3ASdxJVSelY2m8xmN8vMZjEnTx"
			+ "2ClTFS49N8n77Ru0jrSRBYODCKwyYORaD1TJxCirmzmn3VrabiDBPBXYlGnZb5tBBc2hk0uo0IcYXKUiCFH8RkcWGtOGhoFRGCnhqFxx_i0Cx7"
			+ "yiHLjmZaSKEuIIy6QLVrbPy8rx5JC13qNgXk_fQniw43LF9Crl-L2U3xNBZYM9PMr1nYdedREeFl7pAdmfRCJTdDRzwOcQf3aEuqCUgewuo0CS"
			+ "uhNiqUOpRvtFxsK6LY2ErquOaXRfdmJbuAJJI0epiU9oXxarltVTE4owwrRUacBJ2LQ2KQSq3ETcUB4zU7keFO1BOQ23vVeEZiJBGyr0P6xPlN"
			+ "hGDAAA" },
		{ "bpnum.lua",
			
			"H4sIAH-RCmsC_51WbU_bVhT-nl9xpQkp1hKnQRsTSPmwtFI7iW7Tum9WhBznJrXi2K7tdFTTqrQUSIDAmGAvabYWNrRuRYR1L1AI7L9Arg2f8h"
			+ "d2ru91bNJomoaEsO855znPec65xySTKG_q1YqoVeV-t3652CTHR16j3u-ujF8bn0im08nxiX63EUsmkbe7i9IT76KLpcf9bst7dert_OAuPyPb"
			+ "c-e1FffP5YvOE3d3y93cP6813W9PvZ-O0OTkZOodwCX1BbcDhx2yt-3WD7yXHbe9S9r7F1svAPy89pjiu-0mWdoCG7p-V9Y0rJfwh9UKIgevvO"
			+ "M199FXFA31Djd6h0238SNZXAOSkJk0fumdfAc5e6c_A6r7_Q7Z_410Xve7T33W3SOv9SSaGmUN2_74vjltlFRFhBTXiyXgCIEXi78iJcidyoOb"
			+ "ed9MUXmcWQcBDFl_cYUyedRyf98ENc7WnyOwkIV5t1Fz2w1QgdS6lxt77sZryhvInK1vIbL0HM3MqHoBzyIy3yZHm8xYB5bU-Zu_0KezzvuaBn"
			+ "U2Sf3A_XofkvFK2M_Z-jYiK_No2pALAfcWWX1GFk8gKWsgZfLlqvdymdSPyUKz9_de77AGvaGd2JtzO2vwfDl3AujMGYT0nv7hru4A21631Tvc"
			+ "5iXGNEORNTT90U2UQZJ0Yyp1486tlOgYhman8iaoI2pGKZcLHItVXXFUQ0dwGreFGEL8HMJVQzRMrMcBLAFYci5H7WoRjM5drMdoccWpzyzVwX"
			+ "HDFgsy_JWksVtTY7enxu6ANxJFiEO5HH1wDNuxVJ1moa_sRYTmWfH0NUHgaIpm2DhO37BeiNHfYaJFdRYkjIdUs0B15qYYnRFG03lg4nhWQA-p"
			+ "Eo6c1zAwocyRhZ2qBVCyZmM_UYClFEuAluUzFoEBw38EKhoWKiNVR6asWjYLLBh-eQFYWUAZCgVzmsdWgAWeUjkH6emtYVhRahUHTCXsVLAj-x"
			+ "x86AjFijOCoZ_XD_38C__ZHkJIgFUYpKo4YjDtmYHkcSGoM2TGDxyrikd2SdVtB67l_24TiMjOxfDacJcgx7_0AFCzYv62Wq5mTbqRQG3K9Ko_"
			+ "nyMectWfFRZQN7SCPxUhFT8gfI2KZWOtmIAJF9lIMwSLQtLSRFNWynEAjPgxR1OhejFW7CTQ2I-r6n6klUDpBLJEPezZUD3RdhjlD1gfKEGqT4"
			+ "xnCTsbdRk0jSILsRjIGJofcg1lvcBaA8208L2qamE-zpHGUCewh5J-gu8NEPhcvmEfqXqYhYXwl6jiulzBIxWnMg8Zg3mjx5w220ScNF9LRbgD"
			+ "PFSS-Mjmcr72lKMQ3q2gcVw7loU1ZtAa6811Nuo2MAv9cPnLQdVgTUfuRyZ6PwZdCHbVkJ3zY5BmcP3pblLhBcp4D5YSMqW3TPQ2StOtM9jPAa"
			+ "Kk5oLLwTixQVQMXZGduEmVSdFPAnWhXw9J8v8xgaLlwgPEMDJ890N88C0QYlwVSTLKUOE_mImnRdEIAAA" },
		{ "bpdlc.lua",
			
			"H4sIAH-RCmsC_41XW28TSRZ-96-ofUCyZxPHySwZhJSVZghikJgdaZnVPkQRcuwOWDHdnnY7WV6QDWOwgy8QDCbEIXcIN8c7XOLECf4vg6vafu"
			+ "Iv7He62u1LPLMTQcBVp87lO9-5eHiYzUSC4YA3HPN_OUq17mZ57dBMp74cZcZ8Y-PDo6PDY-NfjlacD98w880bdvqMjzUXbzU3dj7HMzz_yny0"
			+ "zCIhlbVubTWqcVFa40fxVnH3czz75SjtGh62Ho2Oj9OjL0dPG9Wa-SjTWt2EJVF6I97X-OIuT-7w_JZ48sncPmwVlqEEDvG3T8TGFrsQCo6eHr"
			+ "mM36xRPTRfHrLf7iyxC4pxLqaf09RZBh-at49bq-tkLOIP6VHWSmR57o65WTFfFaEYETUrCfPpL6L4sVV8j0Px60azfpdX_tusF_jKM9xCxqw9"
			+ "FM9KzXhCPNlrVBdlNAjic_wWqeblTZHaN1_v8eRHXn4mSmmxepvvJnj8CHFdCGsz_vBPoevKv0NqUFuIMiDUqCb4nWUYZlcueH8IzcWk1Hndfz"
			+ "HY1pp4Kt49ggKeSbLJS-euXNKuhgLeTnxwTNH97O_Mx-C-ufJe5HZsr_d24GArmTWPy5DiBx_F4qI8lHE36mWeqpAV-cP3f0VyROETG2Ff-xjf"
			+ "fsnv53jyXav4lgiQqPNktrn5mqde8-1feGobEFkIQPUt820aUIAO4l69Uc1CLyO3ACHPrYn1_VY83zhat4Nq1u83NzJwt7lXY31xQ12jtgPDop"
			+ "TlixvAU2Q3YQZKzcKuKBw0alvmekJqavPHJh287LDRcgd82m5UX_HVB0hX88M-QrZ9-NbLEAglvbTWrD_h1efmahzRNQ4PwSOx9ABQ9FCi-JEi"
			+ "za2ZhbVWvNb89ICI9TyBPBMT3mwQZz5UELhIPWjU3uAtUtbcSrbuZvDQRhl4NI6eiswDyKEiJHwO5yXPyeqHfbGIAgJ5lprlDdimV5Vq4yDJEy"
			+ "Ve2pVv2W_xAv5YSIsnOXOjDEkkWaRBzbRtEmVIzF1dk6FQrKVdUXolVmEgS24SX29bEMeJJNVka4VibZZfynARKE-_5IU9EsjvwXsJm43kd94O"
			+ "99mlmJ8RobWo1wDZ3R4m9gomqr78jMXU0H-Y9ILXX7MzQCNvwZoS1apI5Zv1FXP3HnDkhwXKdfEjzxx2sEM74KVKa2kNSBENjx-K1H32r5_OWZ"
			+ "nO4EWX1WH29bgPHD5-SG3IYrW0jJgJy8VFu6nkdomr39i-2KYaB_fAwDa8zY1dM1dB6lD48hUQRHIax3fMWwfwmudqIn8fzQmwSlsjOKUyyNUA"
			+ "EkhLzumKP_wPbQHO8XwWdiUq7eAs52SZNqqFbo9lTZu1ZURCGUBZprNW_8yQiTtZfvcQ_smUEmgpMupyhbWAP8wu_XiBTbCpqcmzI5OXvx_xGp"
			+ "oWjo7MRCLzEW9Yuzo93RacjakBI6SpDKfuqMfFmH2O5yHNq0UU1Q1lQ9Dln56m-9AsLo1riuqiCGbPLughQ3EjB0E__p2aOvX92VM_nD11GdLM"
			+ "68U7Nj1N_zG0qKGHVLJCH-UHb-CaX3eP-jweW1sgrEWRSXxS1KCL_vZ02a5c80S-n08nqGLzBMDYPLF9_MtXBrlHfDh-CFwtG_EjkUnTC9Z8sQ"
			+ "V0rVJJENLgnKXaZnF8CXmU5U-p-1QEl06SXaTetRvfvZ1BAdCgW92xCbZ3gPqh8qsvo3WAq2a5SEQ3hs9cazMSFYkLFKhs5AIMKb6UnMFLUVzn"
			+ "ZctkX2YdBjrJNZBcxw_nVJsbYsZMGHcRfAy3U0qpt_DCrZ1_bY751SAzbkQUN1542ARxzfDPhBXk2uFGW-3YEJvv1kp2LVMy6ZbCsY7GeVufGr"
			+ "s-o-hQSDfz1qwj1YjHiOkqTogdzP5tHxoOZZDb1vK21SSprrcfA1-UEupF9kWUEq0lyXciRwNMDk_ULBYPsbohHlX6YbSY-SM80KPuySFSPMTm"
			+ "FCUyxFRtwQbG8n_Sw25246Hp9rnXmPkWuuZDxg2a4X1i3bH57KikCyrA8-HTLDRdISyxWFkrzQCVQa2NaQ-WbSMSStglzyXkmsTZPe9VLwYtnw"
			+ "gzJ4mWLne31DkC4rwapLXGQ9H5PEgOQOh-xBgkz6uGol82_LpBsnYUzm23np47ildFL3cPj3rsQwkHG5RyVaa8L1shNWoQ3Tr0noRWLFzONvWn"
			+ "MtbZuGyRtoG-hM36w1HF9ou2E2uN5fl9NoZtBMujPECPmqHF57vIZDhAiTH0mIL-RFW9-Rq7tnhc4eU01gfqK8kUT--AnaL4Qu4UPP8YHMV05i"
			+ "_u8bvH4CiNScsgv_-cp5Z5OSUWt8Veno2eZuaLJdJozRMY4Cvr2HBoLGLfs2zQHiAXx_13WOqohTyuyCUHS0ezXuqeZhKtSW-v_2M9IFA0Nga9"
			+ "gmysG-weUCcGgCpHAZIQwtPRITY61qa1UxHXZUsJKjOxq96rMB-Z94djvcqHWMjTobB6nWypobB0eQZdcc6hVZfE1JQWDtqV0lNCg5ykn26TcG"
			+ "neubBM_AF_7fYYDuJVtxLXCZ1t0-6oEkZYXq_X09VgqVwnOnWs-xcAiPuKNbP71mwMPafn0rObEhGKtf11won7ZG8Z3OXbbgSkr_3PpqB4ugOy"
			+ "pTrwh-qcJKOjTPRML_lDrwf0FhIfZmfG_-bz9Yn2NRoS_KsUZF_hK0-_WYgM6vUBi1J2r--QpjOXaIOamrK-PTM5V-SOjdLufLHA-t63DqntNQ"
			+ "ljh5aSDiedFheQrDhJJEcCLOolR-9URGF2d0lt7qJsj8Qt6lwuOZsdnnl6RJxeSlo9Lpc1sNvXN2UX6_AGPVZXfo6FdOVk4ZAQ7ju94Z_Kz44G"
			+ "mwIn7uV1X8F0rMgn9ofuYlH9tGb0FYtOqw_A6rtsM5OObbdlemyn7W11Ft_i7afYrduThFYjtCny0tNNZAmqjZ5nUNr07j33d8aUPA6ps5q10a"
			+ "Nesb13Ta4T8_3Pd9nO3qc7-1nPw5Prnv57ddtx8GJwoo_iulwtJM1DYPMgARy3RRSq7QEyvTXf_SWhu_bQMYI37CqzvLKV6v4TKv9Pq_S47Dxh"
			+ "KMwB9f8BMgmc2R0TAAA" },
		{ "bppart.lua",
			
			"H4sIAH-RCmsC_41WW0_bSBR-z6-Yl0q2FAyEdneFxENvaittS1XK9gEhZLChVo3ttU2h-7BK2qZcmpBuC5QC2wIFiloglF6SDan4L0vGdp74C3"
			+ "vGM07swNJagozn3L7vzDln3NSE-g1DNG1BHRERcre20Llf2pA39fCoPJFoSfzU1NralPj5qDwZa2pClYOdw2TG2d7Arzar6Wxl_yten8NTH6ur"
			+ "T3Bu7jCZdRceV4prleJ7vLPqTBTcD3knv-i-TB-VF4g9Qq08Iso7GXyQxuV_kC32q3I7ahn7N7mBwNpZeXKYfFizRndk0dA1HxxI8YssLs3gxd"
			+ "fe7iNnasqZ_YzLy3TTW9msFFfd_Vc0Djzd14Suu_robcU4Kme8ZAaxN4Rz772dNbz90t3aqBT3QFopTTvzefAIXvC3F3hpF_-ddCZf4OwuoHEm"
			+ "nuGpN5XiNF776H1erz76Bshhn0ZK1BiB4WSWJWflS6WYrY5n3Zl98O9kJqvPd3BqCS9tQgJxLl_LGMG2kcIT42DiTGZxbp4oFPa8d2-rMylQqA"
			+ "WCB0-_wYvLkEzRHLbaOw1ZuykOyRx-lqkUk5B18OEup3hUKS94qx_cN9teIe8ufnam170DkjYI5m5PErZ7KwTc_nzE-868s5TFEwVnbtf7sktO"
			+ "Yz5P0PjgDpOpTu38gK3clxHY4v0S7OAnoD8OnikTvAbVsIx8dBdFVe3Ursj2Tagujg8H8g5eVcczbvodAHeWC9WVEi7lcGoBSFRTAWHn06bzOA"
			+ "dcnaUtZ24cao2ywiuvvYNFdMMe7BowFcNGleJTnPuLUNtIuTOb9FwR4MC5AsK7c87TLX_1POP_ZGdxedZf5TJ0RQKq-oCool87r6AO1NNzqb35"
			+ "UtfVZsHWddVq7gs6RB_q7WWagyMapELX0Chn8TGE2C5YK7qgw8Fw4CsOrsTeXiJXBkFo35W1GEnAYPuoqdgyp1uCJMJvT8-Zq-1nrref6QJtJA"
			+ "hgh3p7ycLWLdtUtCGIQl7pizBwVzS51haeZ94GVN2SOfIma1KM_DXCHFQ06TwcC8fA2A8Mmeu-xqM_CV-_CyGgbgYCwe6_o0hDst2gQSggU7ZH"
			+ "TA1piurHAwRg2BdHY0jRkCEqphX1IOk-ziDsGI86wj5FTarzHBOsG-KwzFRIJTVEHWMx6f86FEobYvRdEfqvK_dGSN2Rdgf8CRoj4Hw8OiPNJg"
			+ "TTCJLHAEC0RtfguXb2uirRLVDq6xtmWp10F_JTd08dHdPpYC5i4dEFuwEMToxDCQj0zGlMG8Q-dpGvZTjKrlZygYkFJqJgXTZNAgpWf0AUi62v"
			+ "W0NsxUAT-UVds2XNZl6CQ7RYkuixsTyy8lSh_C2_cFrCAHxji5rJpqmbwgVRggSIw1Gg5LH8PqR3DJ2VdPjCPPDy6-zuKexREZmwE3N08sJ8c0"
			+ "vvYPh6Xz9Btwb-aLXQh9UMzTZnhbIa1qNasfAmwBcJfFL44ZIM5FHH9eOi8lFo89oVlF7CpVky5t-myYA4qXZvyb-TFLbVK5Rehv9Xv-yqBLM-"
			+ "mLrdxpApSjJx1K3B0d_7oaImMSFkuKjpVmPBwu5vbaRCvhP1hFqnph3MNyh8x0VDC_TH0UC4B8iIICrhARfIDLgdQXY2Mn6IAf-dLiF9Z-vayH"
			+ "C_bPoGgn_T8vUmMGgFsAhGrQaCX-rHbI0jMwF_dcJRDgZoqVyNXxCg-_JZ4bYyLJvCeUniWoRzcXRMp56A4_SjfE-Z4eG-YO5UMlVaw24oSdik"
			+ "plQjEbGlPERTCD5K4oArTlTrgBpJJU5mVeeVOJlYmFriB7nVESYiEOFsjNDBRhW7DXI7E9ULtuZrn6Z3S5Zu6opmn6IY-SY6pkcGBJt1z6bpRx"
			+ "f9GPMhdjR8EPiw-fCAC80wPhZZsITUqzEylEiH40waRhG634YahhJRoN8_RGjKovSAyJjHmky_B8P2P1Y17bdNDAAA" },
		{ "dlc32fin.lua",
			
			"H4sIAH-RCmsC_71WW28TRxR-z6-Yl0heyd5kTVsqS1YFXkKiOlARxMvKsta743i1mx13dwyKEChE4qGkBEWAqAgV6kuDEGofWhBt0v6ZZm3nKX"
			+ "-hZy57s72hykMffJlzvjPnm3OZM5UKGr17hz7_8jM0frR9evRSbzZQ9PC36PFPo8Onwx9fD98_GL3ZGe3vDXcPjj_uDr_biR69AdXolxfRw1fR"
			+ "n8_nKhU0_vX34Q-7YB09eRs9eDk-2B6-3wG0QJwefX_88fHw2R9geXx4ePzX82j39cnW4fjvvdOj_eGrt-ODn6Mne8MXH072P0RHWyfPtv7Z2p"
			+ "7ziGV66LK-cgPVUfuquuq4g8t93QkQCZBh6LUFfW15QaWEeGGrJeHfXLq5DHBupaoAW2jbnnWh2nV81SPrCa478C3qEB-BsBQqSErrDlFJH_sl"
			+ "tk_ZMMxWS0FOF3UR7WEfdWt3AofiEiUhDRyfWaqq-KtaPTMoaYuKAijLIyEuKQj7NvtM-vTJHVAGmA4CH5FQtU3Y0zDml2vzq7X5NeaTWYFfeW"
			+ "ydHWHJ8W-h-3WkcS5zaFoJOhCzEwkPPACoAgmKYwBK00bggOMYKb0hogt5bzd6Zp_iAHTgmm72cUlvKKheh12o2fFwq4VMOJFPKJipHeYc_C4T"
			+ "4mI7JoVmqOqIBgPMlcIpWcOUehgUAL6Bv2038W3sCeEG9imHxhwkWBKJgwhcEo-oYBvYP4aXaKcM8VAVaRAzcRg7w_gKCiOvsHoFipBOKWKmtD"
			+ "MRrQxDjuOhiGuHdlR_RVcyeu4zp5cZycM4gxxsjZpBimC1k3LOF8OsKAGLOpAFABAUMKsnJUBJSEJwIWUhTX1B5bTbG5Btsd8lRg0qGhrAcksp"
			+ "LK51gZpMRkw4_pVFsmQ63kSJMFG-OJjkP5eG3DEpiomCKAgVsxItkz8Mk5cKjyG-xVFcvNkk647FK6dpgvue2vDMMMShCu0rs8whvKyEVaMJ-L"
			+ "5pueY6VlnjYtuId2plmrTRLGjSRrOwSadV0016xWdSQF73r8ijJWEHwZlRj62y0Q6x151qwnzMJ4Ih94AixUE2A0nVgbao5OQh3DJi90wfFh6n"
			+ "XUbn5uFh8zaGLWUfJC1I3NgOT6qwomSvCZYV4ophgoOABADI9GtBI0DXxIk44478dD5m34znCkdmq6nszIw8GJwz8hlX_3MCxLccs0sksDCwS0"
			+ "ZXEkAlkyt91jTNzFOFTfD8gOAhgLyx_WtAEGWM2VNAXjf5muCjRFevYsqvqBU9x4IPEq5NBojUAxFmWkc-3ITwjhKLxZRINhcJJYrY04E5KiRE"
			+ "O-DyrgwjTBRYOXY5Xic0QGz1EjGbWyC5mAhuOhsstIspAvOrqbpY_ULTqilQx5DfAcQf4nhtsJG1oZ1V4ofgjRG6l0q_djx2-d8FJBw4o4BC43"
			+ "Jx2Tu-E_b4WquWIQoXtMpESTm2DFBFa7XKSGMoraKJVeYvOInd3JubVes8vtAUvKB4eOtFrtKJnOisnpLNeb7f9FnvoTIcVkmYyJI7TzvFs-2M"
			+ "h2aATXuTvzQZWJaMYRAXBty_VoqBMHUMAAA" },
		{ "dlc32timer.lua",
			
			"H4sIAH-RCmsC_5VWW2_TSBR-76840grJltIhpSCtKvWBTVlAKgJBd_chiirXnrSWHTvyJaRCoHIvVWlZLgvbjVaUZQEtFWRZhKq20B9D7YQn_g"
			+ "JnxmM7dsJlHyLFc77znTPfOXNmhoehs7EBh74_CN2lSx931iYmSxBc_S-4uR7efRO03wULt7sv1sP7b4KLrXD7z-71f8Iri9AYHRpGz5V20Nrq"
			+ "bN_pvthC1ym9Rp0jTar6HiWHNQ3Cl6udp7e7j55325c7d591tp7ASBHCjfWPO8t7b6_BcfeU4rtUuEgyhBdv721ugef4FCEsxN7WSvjgJRKh14"
			+ "fLbzt_vA5X_gaHer5jIaTkOw61PAjbm93dFqYYtJ7B6PuFS-HmZri4GrY2ulvPw1frYetGuHYJ7R93Fo-7R5Ua5ZG18apiuhjrhgjX3f0dw-1t"
			+ "bwdL67hVdO6sXYk8w4fXg937yIX7CS8-Ch7fZLvYvBvs3AvvrOy9exqHef2h9SoCYKrB6l-YDaMOHl_p3LqGMoXLN94vLKMw4b02BgtuPQlWHw"
			+ "TLv71fuBksPg5erEVKI3v3zdXu7nUYBQQH7X_DpaXIq7O-Ea4829tcCB_uIAz_B4ttKEL3KVL9Cj_qlu7OsbCmrSomTBw_DeMwfZSc0A3_h_qE"
			+ "7oDtQLk8MbZ_4syx_cSzbdOtVAR68uRRRDMfQhC0f1oz1dEDHqstMe3ZBFf1LdXTbQtwUXLlIQCxjt66Tew6tSTkKiCHUqkwu15FozdHLaiOnX"
			+ "V0rLhnu56jW8yfkOgvUecURxopyjKiVNN2WV9QSxtiv1xkz0Vb1Atgu0RTkLJc3ndsbN-JsX1nMCgMcLL8mtRI07WNAliYch0_TEwIzTPUKUBD"
			+ "ZGwbUcoijMUpIfnUzUGJqb7TKwnjZ2Ed5ews9SSXaSI6F5MUgRA0zviicLGLSwRQzgUeFLZOqSlVGV8VC6wjxUgBRg6AZuNSkgzuDS0anfFnCa"
			+ "bj1xuK6VOpWgBd5ri-ZGYcqhgiPjd783WKIjJQuRyHr1RAsTSQrGjZxgmAS5hIsqB62YWf6jnEEUtjVWNBeahkuw3-GWWQ0aHKdRjCnER_T5gq"
			+ "n0M_w4VxOBhT9RnRxsszK_Em4q0Ow3hM026HxkEEKBpE3YsU09M1JJmqOaepGp2ozApu5Nz5pOgGnQe2qSnFNQibOOwPG3WeT0nvqMQTFfuUJl"
			+ "knKqqhzFLCYlOtjDyVoVT10qSQ3VNmTPRNxRL9jCozEtYKpUly0sJvvUHlDARncwrBr9g6i8eHLYOieuPIjbIkR5QTo6a9pEI3RdP60RgjQjN-"
			+ "eYhH6PHFBOLGkVxqYvcRQmRR9V5lz6ARwQwzwIq6l5mpgpBzwKrCzx6uyAVgQuBcwCmiGljk89meYhvKh-bNJDKNVPq2JCcVNxtMYCLB1WJvXs"
			+ "KEBcX1C9ExYwenpnhzpKZbklrEU1vkZUZEalKa3FQkh2Jbz0GJYzmDWjOSKEFiaA5Lj3hiAkEgtCx-VsQvFQIpMoRCbk3rFxGSsZImRlQmS357"
			+ "IEzMklscKP3_DB2pp2smze53OIrQm2JSDYYuwCivBvfMJSwGbpPnjEwjPbZeHquJVZV5LzTF-Gc-xUyCIK4ovERc6hUg2k_PRYL3WFPugyf9K3"
			+ "OPMZy5iifuVHmAuFbzW8XNDc9fDk-VjoHr-aoB0TAQFzreRbhTdjGTkSpLk0klvFzIzQ21KCzDOQPuTc7KxzRiIuVET0cl2y8pzVHV6L-puMqR"
			+ "QiksElXOyZ4jjF5XX2eMcJ-jHChelbvQ-MYZ1KZxTw_o4fTfF9o-vUIzVxq7jk459kxmLKe3Qk-mdY7SLddTLJW6-bn_XW4mxG4sjTw2P-VFgd"
			+ "nbxWCPFB31VHTHlfo4xYMmvrKioYUDNh-BzVxDjnOoKY6RRzRIkiJry_Evd25mLjSIJ8t975KvPinwLaXN8wozB1EqfPsY-A74BIaIs0eODQAA" },
		{ "hudret.lua",
			
			"H4sIAH-RCmsC_51WW0_bSBR-z6-Yh31IJGIIUndX1bbSQndbHlpQaNUHhCpDbLBq7MietLAPVaClhDQhvUC5X9LLlt4gbLckkAA_hszYfuIv7B"
			+ "mP7SSlK61WAuQ5c853zvnONzNEo8j69Ald-PkCsrNTZ7VMZ0fnj9FYLNr501lt9qy2Uq9UrYWcs_7qNJ0jR8-d9Lwz-YJuzZym82T6LSm8pkvH"
			+ "1ptDUkuT6S-n6alQNAo_yFlL0z3AW7l6HVlHz5ziVzr3jmT2SaFEslv1Srpe-UBzs87znbNazlkp0MV9DkErFZopkMfT5_PZJ8ss6u8qyW7z3I"
			+ "18QZnW2qa1WoFGrIef6RfXb2eDfn2CxkRFE_pH9ftdWItLOGVoiFQqzkzBLm7zVhkOQreVxIiEb2FFNYV-CXfrqiomTSnRa_RLqnxNwTclE_do"
			+ "9xRTGVKlsAlGoVvU7olmn6hJ6p3OjjYkCEKEo_Wp4oRk8HxCj9mblLRwBLWj7lFp-O5NcSguJWB1Q7rPXXhQUCG00Z0ysT7WlcJYh-UszU2RtW"
			+ "3UmhC6zwKN3xjBj8P9OoyVewqeuKYbyh-6hkUVOTM5kmdjoFu1s9oqnd-3v5bJzgFZ3ialvXolX6-tWAvL1vvD-lGeswxAdDZdrwLvH-w_J-2d"
			+ "9__SnH0yT1Y3kCyqpgRVkblNa37TSVft42f2zAdS3gNsms2602T5ITmdA_5zXhI-38wizAXKdKZe0_XieTHUDzbt8qa1DkLKk5lDa64ECPANwm"
			+ "PVuYkAB1RXr-43dOKJbKFE8zv08ClM_Zf-GKJbB5fbu3VNVkbar6USv2nYmIC2BDyOWQePp4EaFEOXEBf7aXqyAxbOylN7sRCwY5d3yfEja36P"
			+ "ruVJtmh93GWTSuiyokqofvCEzOZJccM-WUV3rgrXlbspyPS7Ko4wrVbXye4BB3C1uOpx8VeRPjkhmRIcDzgtfmBX8opiIFLI0zmQbgbU1k7Kb8"
			+ "l0uX0oiaKXEe8IgBqTezkDNDCqPi9BVRwOSPX7yZM3j6ynjxmFJ-s0N-lUl-ydN3YRGD1kUYWlBoVW7QWgAHN84lDHrv3wyH71MTiDdLdAPxVJ"
			+ "pkxflhzYKj0EYHu3yquAzNa75z5Kzpk8IdN5CCGVd6inl-VR9WHQaB9Q3MpUSJERnkhK4b4IenAJDQyY2FC0kcFBpBvMnZlggUclLYQQR-m60o"
			+ "BxeYMdH6brSoQHBTheqB8cZ2Pmm8KImRqCiDZwb7D9w-Bgm5s04kYBMIRAaZCVQbk9gEUQWNT3BQZZJS0B4ewv-_3vTSKD32MDA5qeFPGoB9VK"
			+ "GlTQF_IoHRaHRyUwaIrabLkJpmjMs8gpDe4LnYGLiV440AGVGNx0U8DKmORaoVAO-MBFRKKWYD6XfNDmErkjbzTIiQNoGVaKLujsBuljjBqcUk"
			+ "ghM0QGH8zG7wIbKck1eDm8NU_CcU1wky-yTsIDAyrHlC8Oq7oZtGD-P3zfKezJQ1a0RNhkpXcwTcTaXPeIB85yNTMRap0TSKFXAzBOuT-tOFdu"
			+ "8y0biCPuKReL8AjB3Bn3cWGogceGEvN7at2BjYAgXU14xxiE6t3hTSck2PbS-eJoPip-GKPa2w67DyBC3pnwlcRqYqy0KMN9JzxSm8gOMjewWo"
			+ "_JebnKhmSONumVvfie2AMJD93mpN7qcSlzvwSwuo9-U-Ng-obhoF8ZzuGdNjSOAD0pKobJnRN6o2EXYvw7I8I6l0t4XDBviGOS58Iq9c-0V_V4"
			+ "QEmjbReb7zck6xMWOLjJz_-38_0JoiTQooaDwUVc_IstkWAE8EjAfItu45x2V7zuV4gjeqtIKBRcUvrdwcHQP6KqYKVxCgAA" },
		{ "eval.lua",
			
			"H4sIAH-RCmsC_42Pz28SQRzF7_tXfFMvJWEXIRGTJlwMRi-ePDYbAuyyTFh2NsOPejIrlgpIxcZQLZDGaFppxNZE0xJ20T_GndnlxL_gLC0mJN"
			+ "WazBxm8t7nvSeKQNTqBsRux-LRaCwuRgVRBNb9Tl83aLtOd-peb5uefmCNC-_zGR2PZyc2-zak9aPZmx9zp-GNRnDnbhz8Vm3uNH9ZtcDu9U_p"
			+ "tOuOd-kOPwfsiw3JjUjy8cOIVMZYL82d3iNUqNyvpnWgrff-dEoPhv6ZTTv7bDBi-y9c-5y9PXedHmu1WNOig-ElksP8n_0gIvVAChD3zCQic6"
			+ "fNRa59FNRu1_1PH-mrl7Tx1bVtd9r1-u-80XGEP9h25xIzez71-bnYu-obhA4m1LFoZ4_n0uMaOxysRIA7nngnEz7Yt555zQZ3_CnOd_MGM8ui"
			+ "_cPVnQFex1m-MgmJVR4msLm5IpZlQdjKI12FUpkgQ5NKlcx6Mgy3FjcEiQR3RGQZFCzAAriqiwYyECEaElRDEa6CcUELA9G42uRPfV3BOR4R5n"
			+ "5JCngaUYqapFfSshwSUA4MXA48QT_uepqANVxYg3JeNf4DAEHw9bJSARkkbSi4mMqhJ8vA67W8A8qqqcWAfyt1rKFUQVVNpNzALG3l-ffN2SST"
			+ "MnAWGzlEikslUcsV8rf9GdOsmkvlb18X8AFOAwAA" },
		{ "grdmg.lua",
			
			"H4sIAH-RCmsC_7U6a1MbR7bf-RVdorZKsyvEK96961p8y9ewJGVsXAY7a7MUNR4NQitphowGMEllC9vBBgdCNgtxDHZs_I5jgx-7sYxEqLo_Za"
			+ "MZSZ_4C_ec7p6entGIuDZ7XQma6ek-71ef7rY2krZS-XQyN6USMt39O0LiXR1dv23r7GzrOkQ6uw8f-i-lpa2NOOXL1dJT94eF2uP7--WF_oyV"
			+ "Oz1VmNgvLzpb99yFN9Xvt51rJff2XG3zYaV46ae5y7AKF1afPSOdh94jteuXna316uJCtbRSf7q0X17Hr4T87xvifHEHxsmggVA_1NVJ0xg0NP"
			+ "39jD00YZo2cVaeOtfvOgtXf5q7VN_4oVJ-4Gy93i8vMYTO3nx9s-TcekIGgIfKj4-dBfi-vl_eEAjOGPgJpjjzr53lTWfr28qPnzsLG05px73x"
			+ "g3v9-k9zS9WXpdrmE_frt-7rtZ_mlt3P39T-cdtZeMEmw6dK8TrgdItFd2HFXXxc21yqrn_mfrPNsBBiqTNp3Y6z-QpOXZyrlB4C8e7qW_fJpn"
			+ "P7BiJYulwpLgMs8q-5VfgPZN7dPt39HqkU59zbm-T9D4ZJ_cqu-2rTvbWICO6-dTbuysy4z-9XN7ecx3vO9T2QYm1vA7laXJaxgIYYP5XSF7W9"
			+ "m_VrS4wfUNe_rn5FOE_XnjrFR-7C3yqlZ4DJWZqv3Z_3FQfGAGAqe1vOg-XqzZKzu1a_8bQ-NwcwZOVNd_-WwGrSN60b9tBswdbzyWErk07rFq"
			+ "l_9Z3z_Etn-y3It1IquZ-tkKmCbqVUG7SxctldewGSrr244onwTL-a1ydz6uyQrdoZrZDs120cOmGmdBAoo6K9UixV15bqt-9Vdj6vlH5wtq_W"
			+ "N666t-5UQBjF70Bl9dvfkjODF_6ia7YHGSn0UANXBdua0mwwJ-fxqrv4TfX5IpfMmT60oNrWXv3GVm3vNkiJMIFxG2ciYEKigN1bz8B2nd2Ss7"
			+ "PmLNyt33wgsbhw1V3dRkMFA760Xt3ZpiaKtNjqhZxOGi0VreDGI9CD83DXefGy-j2YaQkMNFK87vI9Z-Nb8B7n2i7IEhEVi_XvSk55rr465-x-"
			+ "Bc4iA7f0j6Yyls7VAvZSKe4wSpKTqpZtnzLwB93RvfumPrdSKYPhLdX2VhHLXLlSfApYwHpr976vbm_Cehm487fdSvF5bWsT5sCn6uoT5_mN6r"
			+ "NHleKr-uoWwIGFztVlGPd0Iwlq9-9O-SWYK5250H8MxHqnvv6lexlizaJvks7WIoim_vcfwQAzRsFWczkwjamcHq9u_KO2XSJIv5rWkzlTTekp"
			+ "heouyHWc-Uj90dfus02IKrXdXcXTJfzDBVy87YwjCBDO_C3Qbv3acm17Dcjj2ll-7X71gJPXkjM1NUeGj_YT0kNi_ad7u38X44Nn-07TwWl_aG"
			+ "Cw_xQO9R5u7x16vz1pm2au0D6WtsZymWk9aV-0vZkQDobGTvb19fb1woJuPnr66Mn-Pnh_ryPZwYd6-4aGTw-eG-vtGzh6Dj51JLv8T71nTtGh"
			+ "jm6P0nF4z5hJc1I34khNgsTUmOJ9nDI0O2MaJGem48lkUmkhJDNODAjF48Se0A2QqT1lGUQ3UvCJLbIB4iefwuu4aZEMvHQmSEHPgZ7jsdZYgi"
			+ "AckjKJPdJqk9-QzlGYYpvgiBkjHY_zmRk2T1E46PHDM1bG1uNsWhJA51WA96tk1zgBmGYhqQH2bFxREtyQNdPQYIoNDJEYjMb-bMQUCmk8B_kq"
			+ "rrQgZM7oiaOnjwMZPHKP9cP0sbETmexUv3VCtbKwENhmk3qIkclR5gEYX0fZhcWFyMUJOo3hQ9t984qZL4barT0IYixOi5hN2gmL2fAgkg4Nth"
			+ "vuza363DoNHnRsySnvOOU19LHl187KNmcnZRp6E3Z64RPYH2WITQswxFc2ZYgvT9CJMkvV1Tvuwpcie4hABKS5tx9CfHO_fg7Bn2fcN68gH_FE"
			+ "C_nony8qO1dF_oEwCsEUEgLnZsZSJyd1q9CEow_5Z48rf3qAMwlKU-4kUAmxIGAop4ZgPeQG1UjBTzKcp_isPhKiVQrawrn6zkZNgs8g0V_0D9"
			+ "Tx0Jl_E_Zh1bIGwMlVRXiqmU0QA4iYhJdc3JsYVzyvblXR-7jTm1nKtD07qccNBYUbM6byF3QrRscNcoR0BGKCFxX4a4csRkFUKlOw42qCXPCp"
			+ "Sl0E65qF_z8G0tTkn0gbuZD8UwIez9HHc_h4nj6e98FDOJhIFj6y7HjqIvk1AIHQkprFp1l8-hifPlYiadByhZOgxrgZlIx2gGTMw1CQHMuphU"
			+ "JckWSEgRHkBHFPk63PWxX771ggUprZLlBA_gA8GuKhxCkBVXRJusgzZbDIGAuqIB_UARAQKYEZ08qljtkXMfqO-1KY0XwLxS9goyxhxzghM5Fs"
			+ "4tQg3hlNRps3DSo6vZAg8GsDYkKhJPAPn2SrhewAGAebMgxvkdMmMvYxc8rgOYeNQSpLgSjkIYQBu4hhTH58KJvJ5QrSOy8j9BSMjau5gt4gJS"
			+ "9vUNZbBZaekN3LGjbMGQDnZyfxIavrkxF5UkBNmS1YhXDSkD3-ZSQzSr8ACRk7aZM_cOwtrGzx8ssSBGM6pAMn1DJnwGPoiiM9oRpBWt5gh7BC"
			+ "1WzTOny8a6xXBxszZ4_iu2-PjMx0PMaBto3HFIGZf0duR1opzzzhZ2w2h8qK_fXVhhMj7dTSxy29MHFCGFB8Rgs6LQS5A9zp1BBuJI7mcpSHwu"
			+ "A4c-EZLYHB_CgdjfZnfELYsqKplQTVjRGLh1nL8imDCIM1kG5QlSca1G4E9a0yMJ6qOWyME16oUhXPCIz84fGMkYrH_ufUGMhlLKawcAz0IsIR"
			+ "Iz8qK1iMQc1lTelCf0x-2sFRT42IepwMWEvxakxCQOdIK_zx1P0JhQvgDaAevThPPuWSCxqBHxsYt75oYWEhymMQC1ST9PtIK5vGsSIVmdEkxe"
			+ "mpCQwVcGgMR4ytD5WMFAbEukRMUfwYRhEdaZLGJjNa9pQ6YwTscbIlwqHQ65kZnoKyQbf4qgTpECLlCKNdYHwmdVbXgni0SERaCNMx0wD3hQhn"
			+ "hfCB-iYjAzm-y-ZtmbbkbJGGYtJQRdMWx3faxNKIfo1yLLri51FPy0kzCvM0pirTRsR_NK0Z1UIxBQIVT5wylulgmsK00ky74FtQvVlRGbIhe7"
			+ "LM-Ncekd2EA_rpbkajAwF7R_yeIwAM-RuTEMirNTgqUk9EYPx3ILWIcI5Mg56op_CILomJBLQzCT_-C6on6A9oYYzQRjOFRbgAEwzGZtTZAMCR"
			+ "TMbng00OlPVBaicB588RCx6EKb7Rjy7oWG7g3yHNtHSv2Gjr1H_PY47mBR1JdIHI_YtSkA90RIOwpUkx1q-_vSQUiNyNeQf_RSWYpklG5gGYzn"
			+ "O1NM0EzdUlwFGic5RqCk4i28eGuqCbANQtw6tIk3CXSv7QwxsdIQgCBo06ncmOwDdYiqpuWBO5z0C8dKsxSR8YIXTDQQfO8YHz3sD5SJA5muHf"
			+ "cSsSBADU4uoj2Jzp6IyimnA-GVRgDejlgPHlnAcbX84rpB3hhUB4GbfZO-OiwK0f0f2adHYARcB2KixcNu2I5DDUw8UrcyWAU2Bvagid_OY_Rx"
			+ "UF3OgQHIvPUOVWSiXnOm_g75fXneIjMmj06iB6kMNxqO1PTuWxwepsv6293NwvL_CjBxhirUln_qGzgl3FcLQvaKrxgWGb2DpK6ZP2RIKYUzar"
			+ "33gwo8PAehfGUboLsxWM9zFaR8RwlBZa9mjEzsD7IiowAEhh8J0Wdqw4K1CA0L2dRxvbakvzOKMxij0QFYHkkVb4IzpsUlD0S-6Qe7d4YWMsAb"
			+ "kxA-FazVgFZE6ED4_YaUYZZ5hyKQQ3zQWHuGXhNSo3ekOOBS3u-Arvmm29zaInBZRSYNuI-ZaOtoqp4XaF-MBzRWDXOeOnN8GOXMsL1tk2uSNk"
			+ "Mv9f-5OonNA8I0TngybZoPmmI7jtQBmB-eEWyRvyjgRPqBlIxsFQJgSlNkqpmfsLzfTgfK-Kx1FawMOYVDXjjCibUlMpGpVCJpUt0O4z62TFg7"
			+ "0OdC66Bt0QGOw-1OHv6Kas5gvpog8z9sTglH3UtlUtyyF0-H3H5lMTFPhvgDQlqq7HhYcHDbrw2IRqpEVvKIrtgjah47kI37tztFBpKP6Oe0R0"
			+ "HcRuje75MZWZRoI29P0WBvlUCGHCpEo5qEPEpkj1PV8j9YgigxD2Vo9nCnmdd00HMhcs1ZpNQtkxpNvDmbxu9eo5Pa3aevwTCjRBQiAObKxwM_"
			+ "abKknOMuU5nH4blABzDu6I0FUCeLRMsbCk0vTTr9RGsZHHmAzvgqWr2YNTJoGAFGjuJFiXQgmE21_cX6bHF87NJ2Fry6tZPKyPm1Ym7fvYOIpy"
			+ "HCOSkCCzFX6iJMdHPzoiDHpw1DgxoqtGtRlnXS6v2aewVheeeckVs98KhOnBvhc2-JQmrbBQlYxW0hO5MxTGRaeE0rKkaDzgN8w2W7XAewKKFl"
			+ "m6sVDyuoez8qEZd2d5BmbKuNccHYH5ozT-KOjiYmrwOwT6ljCBGIwCPGkoU_ksMsRZGCTbfgVpw01aYI8YyOiyIA6MXkGgOjYA-s7KBVLfWQhH"
			+ "ECIt8DwMF7SgCu4t2EEOrP1rpJ4iPL_PO3SP69MJ5svIT4PzB2tdr9nMfmUdkMbMFGSM5jn0nYaiKDgPJH-StrP9D3L8Y2Ck6OdFwDCDdCLErM"
			+ "O8BqXWxfbhLIAzPPQHGDmgqOdmdPyDgQGwI8p6grC83RMDn-ZEwZhppBAVG0XISnSYU1rkIZ7xLVEoeCd2I-OGVF573VojMkHytv-gEYdoM2HO"
			+ "KFJBng4U9c1av_wgdSQtNVrlwwTRZ_UKTfYutyRYNcHNNk3r_-gbUDGZPFjFCPS3B81o9AjEPISBFZ0dcH7Km1We3GBsFEMWkhhqsKg5yD6p2R"
			+ "gVUkLUhGnur-_MMC9_DmQyIRIJsqgEV3lntWchOybwToXiVYSchkYSYRVaHzMvETUlccuVHpVwIzdeisoDcfYBJTyAhKJFpTaDBiQX63n_1C5v"
			+ "B_ZPtEdCty9p0b6nOsvbo-HS3pRO5fL2zxmLby6mFt5MStFOIJMsBBB51QmX_8HofLUBqsDREJdnG6gk5isGZKA02-tTqR_gr_y2j19kDKBOAp"
			+ "d-xCfcwwyMkJERDJ_Jvos2wE16m5Qx71rZ6CgZlZwr37C_FcduImKALcTylBC-zZGpj-KKnStStsJ8eGeXeO8KrU5cxsK8LcyM3p3hwD6hm7zw"
			+ "zRr6lx-uMJD8MpcHk78CVPZEuyn87sneN-6rTe-e1H553V26HLo1VX2-6Gxdca7tVL94sV9ekG-IOfNP6leeiEti2FkBaUXd2Ditf_S-aWb1FF"
			+ "7ZQKOX4w03cpgTuh7BCQmEQJzW1KqjbnjIqBMUr9Iw10Mk7SjwSEgqQ_1KRsvSIIEPlBhpphLqmOCX4FE99XQYDe2bhUkCBZ2cyGBlwoJPwITC"
			+ "G2hhc0zLcUYqBcgek4ZwPsUP8562J6iQYnzf8J_ZNrBbmsyOGm_P0XtEK0_dxe-965H8aiS9HooXUIvL1XsvpMubi3gn8f58pXjd-fIL_4Kkdy"
			+ "kSrBnME-bQduHbz2GSuL3JSKleeV57s-38-BmAYJcS3VuLlVKpsrsmLiNVSverdy9JV_v8qysQ5rUJrxrkVtknt6C8OlSyP5xOrT4iy1K7H_at"
			+ "Xl43COu8tcGoPhxl_549IwhOId6SG_ZbcNKEEG3SltFrtXCJMo7DZiHKaLmJKSMONzER8DuIh28dvHTo52QusoM48Bw7WqiCsGgokqypzPybjR"
			+ "kaRzuCy3z5inCBWwMRLPyUoaca71oErEgJuq45HITk6U6-fiLamPIWVszkFNMfb9eB4X57hbxH3Geb4G2V4lz90jLzMnqncJ3drnZv3eHXh1e2"
			+ "nb3d6tpDenV3FS-tl9edjbuV4o574zu8bs1uXz946jxYr80tOQ9eumsLwkgR9a8AG2i0M_rkKpzC3un4atpfmAksa9ailixuOljyNdn8BVI9Lt"
			+ "Gnca8e7mj-jCqjWjfvdvYhDsp966FexgR6qEM6_o3KBzKUoP1FkhveVQVtjyeJQDQQKYKXafCJFV6E1tm0Mp-ERGfH8TY0jMT4Eum7dy_NzMZa"
			+ "_g-0lS0ogjIAAA" },
		{ "skinrandom_fix.lua",
			
			"H4sIAH-RCmsC_5VWbU_bVhT-zq848oRka0mahNKq0VJpGhNFGtpUqn2ahAwxqUViI-cC6pcp0FLeEuhoGRQoLS0MWpWUdi2LCIz_0uVex5_4Cz"
			+ "vX1zEJmL5EES--5zznOc958Q2HwX79Gtpj18Cu7EL7yeFUPBq_Eo7FwvE4xOOJdnw0fXK4wpb2ay8mnJV5tnbA3j6rTb5i96ZgpA0-5h_hF6rH"
			+ "JbpZlGobW9VynhZnJGep5DxfbgmH8QsjcaCldfZhluMjaCxxOS5wb2tqBszBJLGGNRgyzUwyFrt6clhwnt9ja08hdvWyF4HDAIi4te2_6PwfSM"
			+ "kZe0gn_qlWinRthz4osN0tdO0ydAJ0_hWtHNDJA-fuDp26j5Tp7oOTw1XOBI_WdsSTavnAfnnAk9vgriIIMgDnyToe0OLftdImGtFSgU2hf8E-"
			+ "PLBX7tkrpdr4pr36nk7tVcuz7PWGM1m0H1f-y4-76baBvfunvYiQKx6kAiIggsLH-wtA957U3iyKdFAU-nad5bfpxA5EIQn23Eta2mflCbTGmN"
			+ "Vy0aWHeq0KuLjiKWFXHrL1NTTgBBffIxLXEL4DAYhZOKv7dPZfJz_NFvcQgse2j0rQ25sb1I1fVIvoWAD73TKrrLNnk7XSni8DfuiDOWwL9mYe"
			+ "M6zt3bUf7Th3jzBVpM61cPNHaqyywaaLyNd5vOlzbFMAZdheADMX6c-Y_YNQmxlnH8bgWwzOy64baXCW3zn5BXq0gE959kP9aibjQ1xWPJ4_W3"
			+ "q6UyO3-oDuLtO5p3R7lk4euRkVuNir79ncFls9ZsXnbq8VJrBZeReNHdOJIp0vIOf6Qw-7HSuytEWPl8CNwAlFMmYaUAF6tOil7GpcLc_BUF2o"
			+ "mX2WH-NldpnKA8NGP9FNQ1ZauF6YJhrd7MQaWupoWiNyb2cIpJuqkTKzPbfN0U7dykjCVh8AcmdIk292KvB7EiSi9mU0CchtzQBLI8OWAZqRqp"
			+ "uiWURoIcBuIN9f28C0IKrA9STEAh0FHxPVQ0Y-gq9mHdwwiTDiGC3gfU7d0FhE5fR7EKHL-Ekb0TIeAv-cB0dXjuBaNCTi5swPRNZ1AYMTD04a"
			+ "s73wNI6nbXiGNaZ7Y9Wjed4POLGi-uxFnj3lg459x5a27ekpep83Bt9Zb8cvAkVIvp4aFM2oOXLLuoMH0Yan9Vzw37Q8kCUhiEQiii-RZ4ROuh"
			+ "kxhzRDljoSlzp6blyKEBza3KWmRpSwb1Tp1BulGxAaDSRGLZ1oco5YOEKRAdPKqkSWWnMgYUDAwPyX9JuBEDh7KRVtpdYbidbuRGuPpAhWCsLg"
			+ "VOY0WfHVbu4aPxuVEOsHc9gg8tlcus_0eVZrJsz7qrupsFE_yClKWk95bdbVwRs61nbtjEUuKgx6ujp6Axuxh-B8ct8r0ehZ39hnfH80Utzz2j"
			+ "lPwy8v_6DMkHOZ5qIhjpoy_bOGURsMwQjaiO3QzSfne5RP7xsmWgi6QzzZEMdRmpxRK3MQkB06i5_XUSpXOM7CwO0Ya1Ku8W9PWqOphp-cWoT0"
			+ "F1dAi5L67AYdcj6yO8SkT4Gkv7gUl_g36Mt3UmMXyAY3i_Ln_nB5Lx6leeM0RDFHOQfvzSGfU4ufh_0xvM5n_hySi-YPKnqcP3Vjqf14HNTkDf"
			+ "HQhleEp-gt7Qi_ZggBTncYP-dN7-ZZf8cFEvNXTd2qYccE0zQH435jnb52ECTBmYgxVr4kjqFnAs3csqMt6Qtsm09Qy35JT4RjgQgobpYXEBW-"
			+ "UKimvVy_s1yciCCWlqX65RJXI69vsjUlrpitKVyNxBQLVEZhcSmq_SHIBuunZXLa1_C6sJBfQKx-05DFLata3lW-jmvDYmjkL3rYncNP9-M5ic"
			+ "W7NOB-Wi1X6MxO4y0VX6aCdsvnaH1ml5E-f5m5Xf0_6fkcqKcMAAA" },
		{ "notice_local.lua",
			
			"H4sIAH-RCmsC_4VUbU_bVhT-DL_iylIkZ0pskqlbGykfGCBAGrRa0kpoL5Eb36Qejs0cB1RVnRhVaMgSwrp03QqF0paVbhDK6EoGof0vW65tPv"
			+ "EXdq6vHQJrNSWyr8895znPOee5NxxGmm4qaZxS9bSkCmpBOmmV7K0tdCEaRU55DkX7oh-FI5FwNHrSWjhpPbSaTatUI_NFUtwiP5SdP19aK1tk"
			+ "BZ5VUl63f9_pDYcRWVyzl-bBmzSeWKV9sKJxN41wpaCqbImsnRr6sA_Zz--hQX1GU3VJ5j2vYWxeNVQ-GDxpVSgeQsyCyMqmjzSIrxey1Hb8aN"
			+ "V-cWA9eG0vv7IWN5y3dbK8Shp3oBBSq1q7d-3WT534xupx_RlU8s_sHANmZRwXq_ZRAwgPxsTh_rEhMaHpM58YWJoUExFxQNcySlbs1zS9oKVx"
			+ "Dmum8HVe1zrs7Ppup36P34hpTiWwMQ1LPhL9WOiDXyR28eKlS0FEDur2dh2JkgcoplmCbM6F7XCzHrdIqwasbnG-Kxf7_JYih8ybUzik4oyZMh"
			+ "VTxaG8KRl0ncMhrMlsAaAmML395W2GRmNiqC9u7x3ah2usbhSJW68OSXmTfULLxi8nRweGUsmJK0NCYiKRHBqL94n9A8nRa0PxiCuBZQY3mr8m"
			+ "qYqMnF-_s3bn0CkD1G4uIp8FIksVGA3Z_hlG127WIWxUS9KN49mHztu7Xq3U5aBGiivk4D6Vzfw-WdoBWmBHeFqCIf_4htR2nDtHpFhqHywiX0"
			+ "Ob6-TRA1J-7BwdWQvPnfXK37N1-Hv9234GAM7TYrtZbTfLyJcMzM1amG0fbpD5KqnA7iyBCgz8TUExgNi9F2R7CXw8oX3gZWGY1NlNR17uOusb"
			+ "TuNNF2yp3fze2lr3ZO0cNZydJ6S6Z9fXrPslpjry15y9TQ8S2f8DgkF1pPSLs7_n9cI9hujqZ5-iOOJugIZionhWPu9TDdfrBWdg01R0DSWNm6"
			+ "MazEVVeVPKBnt7ptJ07e_zYOlhIeOQzZBmstjkU8MhxLHKOeqgZFzh8ONB9C1QMqXrKuaQbqDx0xMIG5qiIvMG1iCix8BmwaArEAE8uxzjtDIw"
			+ "vYPIaaKuOyKI4pDT9-M6GXq6nVg4ywXP06oykE_RBX0KazwHB3swMSIKpq6refHspadnOSha8uvNdPJkYjOGYmJezwuyBG8uMBEO5MIBGQVGYo"
			+ "GxWCDBBZEgIA4prNFYRtOKBN9ghJ67e19oLjCApVU9z-i6bF2ydEWVFQn6mgZhMIWBSLwr7Wmxt2uYnAwyTZuASgOjQWSt_NaJsCr_r2RPwI2K"
			+ "VVoCeVJ4v_vvUsGZyUuafEYqqVROmSx4d56uT3Kut2kUsNdFNgvdULLnROaxpM3xs1Ov98wcIvPnI0MdrfOaBDcetFtwW81y5nQZUlLMc9t-Om"
			+ "pl6fKmoWhZVh21xjKKJvPcV14LQigCuSQ1D-4dDXZPxGMUY4PXGRzD71KndzIosVOtdhf2n2aG3E4GXa24UvkXU5CWm7EHAAA" },
		{ "logi_keepidx.lua",
			
			"H4sIAH-RCmsC_81WXU8bRxR9318xj7uqsXBLor44UlS1FaorRaQ8WRZae2fpyttds147jqpWLikBjAlJFOqW2CFuaHEiAlStCjU4_Bg8a_uJv9"
			+ "A7M2t7vf4ofcsDH7tz77nnnntmZqemUOvgAN24-TFqF5bJ6Wnn9RlZKZP69tX5Dnn8iGzskd16q5rvrG42Lw4v80X4TQ6L7ZM_yfMXkBpyKtXL"
			+ "_CY5fNF8t9Gq7zcvKmTr5DK_LExx6I-mZyh0u_pb8_QHsvXGefYPSsmJpLyIg7opK1hBTq1KKqV2tXZ1Xpw3IhkZdSq_OpULDorSWFdR61mttf"
			+ "Oj8_MRxSVrz8lZ3Sn97WyctP-qkLVjHgoQNKi0T1YbzvYxwDnbKz10qEwKNQhunm426w95ytX5mrcYtAnItPG9TbL15Op83W3FKR-4LZRrKGIu"
			+ "amlbS6SDc3hpYQ6nsT1raLYm67dVVcshyCSrlB8waJ49AqXaxw86pbekuIIyqaysZzDqrBYpbif_mPyx7Ky_A16t8q7z9hV04GUEEFCS_988LV"
			+ "CI-ZQi23gOxzOarty14X8YlrPxO8jdrBedg6pTekm2lrlSJ85PIMTaXWwzbndkA-ssRwxJU7eGoUQJmqbKFQpIMxScQ9A3dNAd6S9npLHtlF47"
			+ "5d2-DtDxUftBwym_IYWX7UaDKw8zQ_OfzgS_0r7BFnKOtlAItfafgsbto21yuN5-tUIDy3myt4NuANeHnae7tE4qIeu6qGaMhK2ZhigJmors-y"
			+ "ksKkB0UULfh1E0astxHcdiyLQ8a8FFbLsKu2FdFIi0v8YGsiDAMhA2FEE3oQ5liMLIku9BqrjweQBy4FUsJrnrXQCkm2YyHdGSmGko2n1ato-S"
			+ "t5Aq62nMykG0W8WmRdg4ZqnCUIvmG5o-kGlbmZGJVPVPZEu5Rhpj580dnjegSCg8Qakenrchoa9fT590QjY-M0TVCMCWxUZfHtUYngVMjQZFVW"
			+ "OwGu2GYvcWw4yAoEKCBg-hALo5gxTTLQ61svDWP3tGQmMMDNNGBi8Rt7Cc7Erjm2ZWGqCRHVAwO1ohl4NmpG3g4Laf9XTPVryw7AVF7v70ux6l"
			+ "6D1LTnF6NLEvKHv6f5ajKdQACwtfasnMXPwLjFMRWo26KMxFHj12zsnUFeiRogSHPdQjBlGTt52H2mgoKNLb9_TghzEque5WTAJp_171tTOr5P"
			+ "pbNwWF_iP-DoTQBDotJUeVoA6UIY8nu8rQFyIvDx6k7u0-fMiNI7Bs9laAeunJ9QJcCMnrAdDO2zFb4UATZhdg9CTBMzSPkWginKSYisC3rc9g"
			+ "tnV_lseIPcPyhAlWiPgl7V0DrpDMCpExx3Rk9J15bduoE8cJ2K6hx9ThsF5hWHdjTG_hJTQWyg2ylryeTcDBHOAXJwxZy2FlFp4TcWmiK5hr3T"
			+ "TpWv7hYx91ACXiAfTtd77zx3eSeM9z2uQE2h4fjlc8ACpIwjjJwS5Lgl_yIcsOeJE3ZlsaTkP89JBvtURykmM5Hk_mfz9AIWZN9nALvkqnRyQM"
			+ "bgZ6c_Th6QnADAwfB-510LW2d4l_7PgC2AHh_6jpfxoFbyuKGApOB1hfbDhS74Z4X4j0zpho1EzGYsK_ngE35zoMAAA" },
		{ "swhall_fix.lua",
			
			"H4sIAH-RCmsC_5VWbVMb1xX-zq-4s5nOrBohJMBphxnaoY4LzCh1WpHmA_WQjbSIHS27mt0VHk_qjIRtEJg3e-zUAWzAmJo65sWJbYSB6r_Euq"
			+ "vlE3-h59x7d7USxJP6g9Hee-5z3p7n3NveTuovX5JLn1wi3uzk2fEyfnV1E3d17X1xjlZvuber7voJXTt8X5yn01P02bT7aK2-VXbX75Gujm5S"
			+ "q8y7C9tedaWtHaAW9r1XG4CSiHeeHZfrW0_qR4ve_q360tTZ8Yy7s0krlbPjuUS8C3a96gO68oSuvaOr-_TZc7pwJ0FfTaLdfsWrrpJ4RwJsvT"
			+ "f7tCz2a4dr7o8bdHGevntwdsw88n8ASLzqtLswUzu8S5cWYKEbPLhrW_XVu0G8AF2fPIQfdGnOXT8IoN4XJxGKLqzRlXU4RnefuuWD-g97JNEd"
			+ "J_WZMlh6B2u1yqz7-ojObrsPDmERYqtVZuiz2-7OUe1os75eAnxInUf18711MmAWbDXG_79qfK4rN1RryFIMm3SQq8YVXZ1QHNPqsyxtQs3AGr"
			+ "McUvRc7LI5ntdVR_2Tks4NmQOKrv-1oNpOkHB9-TbdnXPLS6f3_0N3lujU9xCEVyzVjiA-yOqAXEp0JOJYP3f1JfQSDrAiQSbu6gyY1U4e8qC9"
			+ "gz3639t04QjTm90StcAENnhAfy5YhuYULMxh0HBUS0k7agZjSjmK9aVmjwUWSKVapehtzNH9V-6jvSDer7RR4lsnzayW7ulXnb60M5iRI-TbXp"
			+ "Lo_B1xxlSDWCrgGGRU0W2VqEbmK8ggQOGpkOBob-L3wJEIAU8EU-XNra-8dhe2BBI26ahYOyyf3joBptLScijBp80xxS6PqencZdPIaI5mGuR0"
			+ "eo4FLtpi5_oLWkbFyC8XLEs1HFyD-Ht7iaHp5-Nvit0rzpHmk4QuvqCr26Cy09I0UvzgR95T1ty3dGXHnZumxw95T0F97r_eujPzXDWnj5-g07"
			+ "CHRIK4jzf4GXpn2119weHIz1P3iVu6z4Jkv2eKwAGuCg6O7GhJHg-wLHxxlJbdnx7ifFjZq50sQtS1dyDc7bB8IUav-n2t8qI--9YtlrjQiVv-"
			+ "DuVIwBimBHCjVtlBeqxUA515G1tAG_flRkPRzWxJqU4KpHKDqcAXR0bWMlGSiGDnd4DTB7V3C3zEuG9K9e27p5ObANlCa9aLN_uQMbCG7j5yvz"
			+ "sEttDFTSaVeSzGD3ugJ4LckhPx-Mddv9UyEUIP3xL7hpEmUHz3sY9HDyfBNVRlZOQzLVdIXUdZ_L2TuOvT3u4--ZhkTEMd1jLXGiuJTlJ_fh9m"
			+ "LQSJKG26mVZ0krzaT3qJ9GlPx6epgY6YY5q63TFiXx8DwJhuZiVhN1ow0qxBsCbHYrFIGyFiB85rZszMq4YMaFEiKRLuAoMN04HtMEFBWsFBBw"
			+ "5-cxM-R02LaPCRiBJb1dW0I0sfSVGCXiAR4gxr12DXMW3H0oysLAsjjZtEIgJ1tOe6pTmqzM1igDquANTwb6AMAGfaMUcbV-VIJEoc5WtdjaVN"
			+ "Iw0WDoRMJFiV_mGwyEd70rppg2UbArdBIpZyPas68ghm11xyienQsQoqyxNOi0wlMyex83DW_oWzUXYw4vdiIAlphl2xCcCYCHFxm1SrTRNhA7"
			+ "MvrnS32MFKsNs_2LIJE6JfGVcHDRtsIF_nRl6VB5JsRkqsWBKBJrHl1MXLgH_hev8gX_YJJPl1QiJJdk7L95BxzbahZSSj5m0sivAeDRxGGz6i"
			+ "AWzkgmKjOGBcM2GXvNdr3utNlFy5Sqfu8JnDHgldqEWYCv78KOGgOHdrl-Emg9uskzQGxvQLevDKu3UC0oZbV5RzqO9v_VeGUkhnvOyibOzcFJ"
			+ "uoRE50_q0rNl4jsBQPrUAXHTSTfL05WjpnM6NWAdpoKjf0lx0n7CKAhTx867JvCVcE2xtI9oj-fmZm4CTKpXEcXgOqjp7_KDWUqWTRd3viAsw2"
			+ "nGTCM4q2f9BfE0DQpNgX6C0PDw_MS0vbscYVlESzv8C2nNV8_jcgFcv6AESfrkPpTMu-OnoZqmZ_qTljQ0qWIeGZPrYbEsWIJh4OEnciEkMvip"
			+ "HBvz1J1cg6Y1AVICxLuKk6ecvMhsfUSJRoGaIZRMsrmmXLovU4p0JZTAQduaAnuJlK9rB7b9D4HBxYqm3LOOyFa8LcDn_EnMPkbpp-ExEeYxBi"
			+ "umD9MgH4ZiopXg-Ny6xBAyEh1r4okYEy3zI4VJrvdCAZM_osVRnMsOGZtVtGKEYKZY9K4UPgW0zQFgYjtxlpfJLzv5Apvzb45x9I1yfxeOvtQZ"
			+ "jAi_TZMmiVJAjdX4T3CWi12yb8LkddfpC2IlPNYOM1CizAxPy8eCq8bg2p-WdtDenQlPs3PmCQuECOhKD9LfQRCTu5CWX7p2AnpI74UP7GSBDD"
			+ "kkUQmhNg56-yMYrLMDlhmUNxgjBIObj4SLs_fSJQXXgQhMDxUeG_C-sbu3T3CT6y_OcVlBhGKjxVTktVemcetmonq275UUetclR_OHf6-Km3t-"
			+ "c9_zddvBeEheWCSkAbIF6WODiNM535FWIiDGrDi8XuUykuSsIyECihaH-dGAMAfIcEL6ImmEao-ZBm_X_n5JT_FdoN-c23vg3OuzVzUaKyoXfO"
			+ "mSA9-PvgM_S8Z0GKtDCU4JlEtDALzVxYp-AeHz-Mxb3MWBBawqbxlVYCS9gsviXa1hpBcM0F9GuxCBoCJrmWva8Bs3nNJ_T5r8Zv_xf_K8pyrq"
			+ "x4UQxBQFasL5ORu2PxKBs4oo5iXkH5NANUBbSbwHeaoNZw4lrjd-e1SNv_iR5-rvwPLSkXIgIRAAA" },
		{ "rb_noconfirm.lua",
			
			"H4sIAH-RCmsC_51UUVPaWBR-51fcx2QmMiRE0Acfujt2x4e6M055cpidKMFmhMCEsLQvO2ltFWopuG21olsWF93WWtRu18II2_-ycG_Ck3-hJ7"
			+ "kJIrp9WMbg5XznfN93z7k3Y2MIl5_j9Xp_rdj70jBrDatRx-2WebhlrR3ip28hghuVi3bePDpC46FJZD19dNF-BiB5nDcL-Yt2wTc2hqyDVXNn"
			+ "s9es49I-2VwjNQAqNoDQ3fv6XCohz8kLWSUR899V0hm-azwzC63-qy9do3yra2zgk1Vr7z31AOz_Ggfk9TEuH1A_XrzaNYqXnJTPpgsCHXnZwq"
			+ "XXuPMCF4qkYPSNgrujymOq1GtXcGmTnOXx54-wI1zegByy_m6QAHvsNYuQYBlb5Lcy2dyGvYEZ6gTn10hx79KDdbJivnyLO3vEeIgbb8jf67Dh"
			+ "yIz_x7SsMnfkTEZakr9L3ecQ7Qb-sGUeHfSaHznk9njnDVDEs-qirqRUFnR650-QgHDpkU2PNzq95gdc_AulF6VEghkuYhFunSFN1rOaatc1i7"
			+ "htwMAu2ju4fmp92sf57b5R6rV_x8-rfePc-mfDTeuc4hdF_OQMN1YoIamtdg1HkA4U9mBun-POK7L1juxWUWQGDB1bKx2ye4hPTs3zQxBxd4l6"
			+ "rSoFYXQ4_x4aadX2e82H9Cy4vPRDjkvmn7-SPwxShQyDHNXAkbnzCedPkEcHfbaP3OdTIEI5TUrDQMiugesVFAwEENTDPGzWRApagrzWoaSynJ"
			+ "1bmE19n1LjipYUGHY0Q1Ezut1ED4igKaRJuSVZZ376gUPz85GZaJT1KXGkP0jLTIRFv0xBVJcWEnI0ilKaG3d8uqBHDrh-D9zTcaC4lMjISFZj"
			+ "rlTywW11VO3OiOHbqqvuJAO7qiSQpMYQFURTUxQZ1tG17LDMLA8iGV1T1CX_4j1JYwRhkuPDIY4PipwQFDg-BE-Yh3UQYuMcL8JamOD4SR7iot"
			+ "eZWeEmHhFqxgNQG-D4CeAJhjgnPgHx8ARdh0XIEelahLU4TrVsjWCY1gYBC016WmlN_hnU6CbdmD12iHnNZXIcknh4BA75_X6vMrUMcTUJifRy"
			+ "6ClqmUM5p4-AO_2zU-xZXV5HmJYNOOOUeJbCtPgKJLjQyJRtcrc7cUWNMba3WXjgzx4Iax-Va7gwhDsk3iYG_kGO2r4yYnu63uOG7JZd64mDS7"
			+ "nMN88X57SW9XlHyvnpGzpMDg2YGNyVa17cuzMtXrs90-KV6zMt_tcFmhbh9Z-UtRH8ZiXoo5wBrcDoddaVxWWG_bZZr5j-H0NMAL54apJCU85b"
			+ "ZbSODmRw_lg08Oy_FYsxvD_AOfqsnU17_z9KbnhluR7m51PL0ajvK49LizKXBwAA" },
	};

	/// <summary>全部内嵌脚本的文件名。</summary>
	public static IEnumerable<string> Names => Payloads.Keys;

	/// <summary>
	/// 确保脚本已在 ASCII 目录里落地，返回该目录（正斜杠，可拼 lua 路径）；
	/// 全部候选目录都写不进去时返回 null，交由调用方走旧的回退链。
	/// </summary>
	public static string? Ensure()
	{
		foreach (string dir in CandidateDirs())
		{
			try
			{
				if (Materialize(dir))
				{
					return dir.Replace('\\', '/').TrimEnd('/');
				}
			}
			catch (Exception ex)
			{
				Log("落地失败 " + dir + " : " + ex.Message);
			}
		}
		return null;
	}

	private static IEnumerable<string> CandidateDirs()
	{
		string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		if (!string.IsNullOrEmpty(local))
		{
			yield return Path.Combine(local, "MikuSB", "bp");
		}
		yield return Path.Combine(Path.GetTempPath(), "MikuSB-bp");
	}

	private static bool Materialize(string dir)
	{
		Directory.CreateDirectory(dir);
		string stamp = Stamp();
		string mark = Path.Combine(dir, "_ver.txt");
		string current = File.Exists(mark) ? File.ReadAllText(mark).Trim() : "";
		bool stale = !string.Equals(current, stamp, StringComparison.Ordinal);
		int wrote = 0;
		foreach (KeyValuePair<string, string> kv in Payloads)
		{
			string path = Path.Combine(dir, kv.Key);
			if (!stale && File.Exists(path) && new FileInfo(path).Length != 0)
			{
				continue;
			}
			File.WriteAllText(path, Decode(kv.Value), new UTF8Encoding(false));
			wrote++;
		}
		if (stale)
		{
			File.WriteAllText(mark, stamp, new UTF8Encoding(false));
		}
		// 权限自检：写不进去就换下一个候选目录。
		string probe = Path.Combine(dir, "_write_test.tmp");
		File.WriteAllText(probe, "1", new UTF8Encoding(false));
		File.Delete(probe);
		if (wrote != 0)
		{
			Log("内嵌脚本落地 " + wrote + " 个 -> " + dir);
		}
		return true;
	}

	private static string Stamp()
	{
		StringBuilder sb = new StringBuilder();
		List<string> keys = new List<string>(Payloads.Keys);
		keys.Sort(StringComparer.Ordinal);
		foreach (string k in keys)
		{
			sb.Append(k).Append(':').Append(Payloads[k]).Append(';');
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).Substring(0, 16);
	}

	private static string Decode(string payload)
	{
		string b64 = payload.Replace('-', '+').Replace('_', '/');
		switch (b64.Length % 4)
		{
		case 2:
			b64 += "==";
			break;
		case 3:
			b64 += "=";
			break;
		}
		using MemoryStream ms = new MemoryStream(Convert.FromBase64String(b64));
		using GZipStream zs = new GZipStream(ms, CompressionMode.Decompress);
		using StreamReader sr = new StreamReader(zs, new UTF8Encoding(false));
		return sr.ReadToEnd();
	}

	private static void Log(string message)
	{
		try
		{
			lock (Gate)
			{
				string dir = Path.Combine(Directory.GetCurrentDirectory(), "Config", "Logs");
				Directory.CreateDirectory(dir);
				File.AppendAllText(Path.Combine(dir, "bp_scripts.log"),
					DateTime.Now.ToString("HH:mm:ss") + "\t" + message + Environment.NewLine);
			}
		}
		catch
		{
		}
	}
}
